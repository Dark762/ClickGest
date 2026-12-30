using ClickGest.Shared.Inventory;
using System.Data;
using ClickGest.Application.Features.Catalog;
using ClickGest.Domain.Subscriptions;
using ClickGest.Shared.Abstractions;
using Dapper;
using Npgsql;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class CatalogStore(IDbConnectionFactory factory) : ICatalogStore
{
    private const string ProductFields = """
        SELECT p.id AS Id,p.name AS Name,p.sku AS Sku,p.category_id AS CategoryId,c.name AS CategoryName,
               p.unit_code AS UnitCode,p.base_price AS BasePrice,p.tax_percentage AS TaxPercentage,
               coalesce(p.is_active,false) AS IsActive,p.catalog_version AS Version
          FROM Management.products p LEFT JOIN Management.categories c ON c.id=p.category_id AND c.tenant_id=p.tenant_id
        """;
    private const string Filter = """
        WHERE p.tenant_id=@TenantId AND (@Search='' OR strpos(lower(p.name),lower(@Search))>0 OR strpos(lower(coalesce(p.sku,'')),lower(@Search))>0 OR EXISTS (SELECT 1 FROM Management.product_presentations pp WHERE pp.tenant_id=p.tenant_id AND pp.product_id=p.id AND pp.is_active AND strpos(lower(coalesce(pp.barcode,'')),lower(@Search))>0))
          AND (@State='all' OR coalesce(p.is_active,false)=(@State='active'))
        """;
    private const string Plan = """
        SELECT p.max_products FROM Management.tenants t JOIN Management.customers c ON c.id=t.customer_id
          JOIN Management.subscription_plans p ON p.id=c.plan_id AND p.is_active
        WHERE t.id=@TenantId AND t.is_subscription_active AND c.is_active
          AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
        """;
    public async Task<CatalogPage> ListAsync(Guid tenantId, string search, string state, int offset, int limit)
    {
        using var c=await factory.CreateConnectionAsync();
        var args=new { TenantId=tenantId,Search=search,State=state,Offset=offset,Limit=limit };
        var products=(await c.QueryAsync<ProductRow>(ProductFields+" "+Filter+" ORDER BY p.name,p.id LIMIT @Limit OFFSET @Offset",args)).ToArray();
        var categories=(await c.QueryAsync<CategoryRow>("""
            SELECT id AS Id,name AS Name,coalesce(is_active,false) AS IsActive,catalog_version AS Version
            FROM Management.categories WHERE tenant_id=@TenantId ORDER BY name,id
            """,args)).ToArray();
        var total=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products p "+Filter,args);
        var used=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products WHERE tenant_id=@TenantId",args);
        int? capacity=await c.ExecuteScalarAsync<int?>(Plan,args);
        return new(products,categories,total,used,capacity is >= 0 ? capacity : null);
    }

    // Customer first, then tenant: consistent with plan changes and invitation allocation.
    // Serialize category references, archival, capacity and tenant role changes.
    private static async Task<bool> LockAndAuthorize(IDbConnection c, IDbTransaction tx, Guid tenantId, Guid actor)
    {
        var args=new { TenantId=tenantId,Actor=actor };
        var customer=await c.ExecuteScalarAsync<Guid?>("""
            SELECT c.id FROM Management.customers c JOIN Management.tenants t ON t.customer_id=c.id
            WHERE t.id=@TenantId FOR UPDATE OF c
            """,args,tx);
        if(customer is null) return false;
        if(await c.ExecuteScalarAsync<Guid?>("SELECT id FROM Management.tenants WHERE id=@TenantId FOR UPDATE",args,tx) is null) return false;
        return await c.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM Security.tenant_users m
            JOIN Security.users u ON u.id=m.user_id AND u.is_active
            JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=m.tenant_id AND r.is_active
            JOIN Management.tenants t ON t.id=m.tenant_id AND t.is_subscription_active
            JOIN Management.customers c ON c.id=t.customer_id AND c.is_active
            JOIN Management.subscription_plans plan ON plan.id=c.plan_id AND plan.is_active AND plan.max_products>=0
            WHERE m.tenant_id=@TenantId AND m.user_id=@Actor
            AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
            AND (SELECT count(DISTINCT p.code) FROM Security.role_permissions rp JOIN Security.permissions p ON p.id=rp.permission_id
               WHERE rp.role_id IN (SELECT er.role_id FROM Security.effective_tenant_roles er WHERE er.tenant_id=m.tenant_id AND er.user_id=m.user_id) AND p.is_active AND p.code IN ('catalog.read','catalog.manage'))=2)
            """,args,tx);
    }
    private static Task Audit(IDbConnection c,IDbTransaction tx,Guid tenantId,Guid actor,string action,string entity,Guid id) =>
        c.ExecuteAsync("""
            INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id)
            VALUES(@TenantId,@Actor,@Action,@Entity,@Id)
            """,new { TenantId=tenantId,Actor=actor,Action=action,Entity=entity,Id=id },tx);
    private async Task<CatalogResult> Write(Guid tenantId,Guid actor,Func<IDbConnection,IDbTransaction,Task<CatalogResult>> work)
    {
        using var c=await factory.CreateConnectionAsync();
        using var tx=c.BeginTransaction();
        if(!await LockAndAuthorize(c,tx,tenantId,actor)) return new(CatalogIssue.Unavailable);
        try
        {
            var result=await work(c,tx);
            if(result.Issue==CatalogIssue.None) tx.Commit();
            return result;
        }
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.UniqueViolation &&
            ex.ConstraintName is "ux_products_catalog_sku" or "ux_categories_catalog_name" or "ux_presentations_name" or "ux_presentations_barcode")
        { return new(CatalogIssue.Duplicate); }
    }
    private static async Task<CatalogImportPreview> ValidateImport(IDbConnection c,IDbTransaction tx,Guid tenantId,CatalogImportPreview parsed)
    {
        if(!parsed.CanConfirm)return parsed;
        var args=new {TenantId=tenantId};
        var categories=(await c.QueryAsync<CategoryRow>("SELECT id AS Id,name AS Name,coalesce(is_active,false) AS IsActive,catalog_version AS Version FROM Management.categories WHERE tenant_id=@TenantId",args,tx)).ToArray();
        var skus=(await c.QueryAsync<string>("SELECT lower(btrim(sku)) FROM Management.products WHERE tenant_id=@TenantId AND nullif(btrim(sku),'') IS NOT NULL",args,tx)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int? capacity=await c.ExecuteScalarAsync<int?>(Plan,args,tx);
        int used=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products WHERE tenant_id=@TenantId",args,tx);
        var errors=parsed.Errors.ToList();
        if(!new PlanCapacity(capacity).CanAddProducts(used,parsed.Rows.Length))errors.Add("La importación supera el cupo disponible del plan.");
        var rows=parsed.Rows.Select(row=>{
            var issues=row.Errors.ToList();
            if(row.Sku is not null&&skus.Contains(row.Sku))issues.Add("SKU ya registrado en esta empresa.");
            if(row.Category is not null&&!categories.Any(x=>string.Equals(x.Name.Trim(),row.Category,StringComparison.OrdinalIgnoreCase)&&x.IsActive))issues.Add("Categoría inexistente o archivada.");
            return row with {Errors=issues.ToArray()};
        }).ToArray();
        return parsed with {Rows=rows,Errors=errors.ToArray()};
    }
    public async Task<CatalogImportPreview?> PreviewImportAsync(Guid tenantId,Guid actor,string? csv)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        if(!await LockAndAuthorize(c,tx,tenantId,actor))return null;
        return await ValidateImport(c,tx,tenantId,CatalogCsv.Parse(csv));
    }
    private sealed record ImportReceipt(Guid ActorId,string Hash,int Count);
    public async Task<CatalogImportResult?> ConfirmImportAsync(Guid tenantId,Guid actor,CatalogImportRequest input)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        if(!await LockAndAuthorize(c,tx,tenantId,actor))return null;
        var parsed=CatalogCsv.Parse(input.Csv);
        if(input.ConfirmationId is null||input.ConfirmationId==Guid.Empty||parsed.Hash!=input.PreviewHash)
            return new(parsed with {Errors=["La confirmación no coincide con la previsualización."]},0);
        var args=new {TenantId=tenantId,ConfirmationId=input.ConfirmationId,Actor=actor};
        var receipt=await c.QuerySingleOrDefaultAsync<ImportReceipt>("SELECT actor_id AS ActorId,payload_hash AS Hash,created_count AS Count FROM Management.catalog_imports WHERE tenant_id=@TenantId AND confirmation_id=@ConfirmationId",args,tx);
        if(receipt is not null)
            return receipt.ActorId==actor&&receipt.Hash==parsed.Hash?new(parsed,receipt.Count,true):new(parsed with {Errors=["Identificador de confirmación ya utilizado."]},0);
        var preview=await ValidateImport(c,tx,tenantId,parsed);
        if(!preview.CanConfirm)return new(preview,0);
        var categories=(await c.QueryAsync<CategoryRow>("SELECT id AS Id,name AS Name,coalesce(is_active,false) AS IsActive,catalog_version AS Version FROM Management.categories WHERE tenant_id=@TenantId",args,tx)).ToArray();
        try
        {
        foreach(var row in preview.Rows)
        {
            var id=Guid.NewGuid();
            Guid? categoryId=row.Category is null?null:categories.Single(x=>string.Equals(x.Name.Trim(),row.Category,StringComparison.OrdinalIgnoreCase)).Id;
            await c.ExecuteAsync("""
                INSERT INTO Management.products(id,tenant_id,name,sku,category_id,unit_code,base_price,tax_percentage,is_active)
                VALUES(@Id,@TenantId,@Name,@Sku,@CategoryId,@UnitCode,@Price,@Tax,@IsActive)
                """,new {Id=id,TenantId=tenantId,row.Name,row.Sku,CategoryId=categoryId,row.UnitCode,row.Price,row.Tax,row.IsActive},tx);
            await Audit(c,tx,tenantId,actor,"CREATE","product",id);
        }
        await c.ExecuteAsync("INSERT INTO Management.catalog_imports(tenant_id,confirmation_id,actor_id,payload_hash,created_count) VALUES(@TenantId,@ConfirmationId,@Actor,@Hash,@Count)",
            new {TenantId=tenantId,args.ConfirmationId,Actor=actor,preview.Hash,Count=preview.Rows.Length},tx);
        tx.Commit();return new(preview,preview.Rows.Length);
        }
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.UniqueViolation && ex.ConstraintName=="ux_products_catalog_sku")
        {
            return new(preview with {Errors=["Existe un SKU repetido. No se registró ningún producto."]},0);
        }
    }
    public async Task<CatalogExportPreview> ExportPreviewAsync(Guid tenantId,string search,string state,Guid? categoryId,bool uncategorized)
    {
        using var c=await factory.CreateConnectionAsync();
        using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var args=new {TenantId=tenantId,Search=search,State=state,CategoryId=categoryId,Uncategorized=uncategorized};
        const string categoryFilter=" AND (NOT @Uncategorized OR p.category_id IS NULL) AND (@CategoryId IS NULL OR p.category_id=@CategoryId)";
        var stats=await c.QuerySingleAsync<ExportStats>("""
            SELECT count(*)::int AS Total,count(*) FILTER (WHERE is_active)::int AS Active,
                count(*) FILTER (WHERE category_id IS NULL)::int AS Uncategorized
            FROM Management.products WHERE tenant_id=@TenantId
            """,args,tx);
        var categories=(await c.QueryAsync<CategoryRow>("SELECT id AS Id,name AS Name,coalesce(is_active,false) AS IsActive,catalog_version AS Version FROM Management.categories WHERE tenant_id=@TenantId ORDER BY name,id",args,tx)).ToArray();
        var matching=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products p "+Filter+categoryFilter,args,tx);
        ProductRow[] rows=matching>CatalogExportPreview.Limit?[]:
            (await c.QueryAsync<ProductRow>(ProductFields+" "+Filter+categoryFilter+" ORDER BY p.name,p.id LIMIT 5000",args,tx)).ToArray();
        tx.Commit();
        return new(rows,categories,stats.Total,stats.Active,stats.Uncategorized,matching,CatalogReport.Hash(rows));
    }
    private sealed record ExportStats(int Total,int Active,int Uncategorized);
    public async Task<string?> ExportAsync(Guid tenantId,string search,string state)
    {
        using var c=await factory.CreateConnectionAsync();
        var rows=(await c.QueryAsync<ProductRow>(ProductFields+" "+Filter+" ORDER BY p.name,p.id LIMIT 5001",new {TenantId=tenantId,Search=search,State=state})).ToArray();
        return rows.Length>5000?null:CatalogCsv.Export(rows);
    }
    public Task<CatalogResult> SaveCategoryAsync(Guid tenantId, Guid actor, Guid? id, CategoryInput input)
    {
        if(!CatalogValidation.Category(input)) return Task.FromResult(new CatalogResult(CatalogIssue.Invalid));
        return Write(tenantId,actor,async(c,tx)=>{
            var actual=id??Guid.NewGuid();
            var args=new { TenantId=tenantId,Id=actual,Name=input.Name!.Trim(),input.IsActive,input.Version };
            if(id.HasValue)
            {
                var old=await c.QuerySingleOrDefaultAsync<CategoryRow>("""
                    SELECT id AS Id,name AS Name,coalesce(is_active,false) AS IsActive,catalog_version AS Version
                    FROM Management.categories WHERE tenant_id=@TenantId AND id=@Id
                    """,args,tx);
                if(old is null) return new(CatalogIssue.NotFound);
                if(old.Version!=input.Version) return new(CatalogIssue.Conflict);
                if(!input.IsActive && await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.products WHERE tenant_id=@TenantId AND category_id=@Id AND is_active)",args,tx))
                    return new(CatalogIssue.CategoryInUse);
                await c.ExecuteAsync("UPDATE Management.categories SET name=@Name,is_active=@IsActive,catalog_version=catalog_version+1 WHERE tenant_id=@TenantId AND id=@Id",args,tx);
            }
            else await c.ExecuteAsync("INSERT INTO Management.categories(id,tenant_id,name,is_active) VALUES(@Id,@TenantId,@Name,@IsActive)",args,tx);
            await Audit(c,tx,tenantId,actor,id.HasValue?"UPDATE":"CREATE","category",actual);
            return new(CatalogIssue.None,actual);
        });
    }
    public Task<CatalogResult> SaveProductAsync(Guid tenantId, Guid actor, Guid? id, ProductInput input)
    {
        if(!CatalogValidation.Product(input)) return Task.FromResult(new CatalogResult(CatalogIssue.Invalid));
        return Write(tenantId,actor,async(c,tx)=>{
            var actual=id??Guid.NewGuid();
            var args=new { TenantId=tenantId,Id=actual,Name=input.Name!.Trim(),Sku=string.IsNullOrWhiteSpace(input.Sku)?null:input.Sku.Trim(),input.CategoryId,input.UnitCode,input.BasePrice,input.TaxPercentage,input.IsActive,input.Version };
            if(id.HasValue)
            {
                var old=await c.QuerySingleOrDefaultAsync<ProductRow>(ProductFields+" WHERE p.tenant_id=@TenantId AND p.id=@Id",args,tx);
                if(old is null) return new(CatalogIssue.NotFound);
                if(old.Version!=input.Version) return new(CatalogIssue.Conflict);
                if(old.UnitCode!=input.UnitCode && await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.product_presentations WHERE tenant_id=@TenantId AND product_id=@Id) OR EXISTS(SELECT 1 FROM Management.stock_lots WHERE tenant_id=@TenantId AND product_id=@Id) OR EXISTS(SELECT 1 FROM Management.commercial_order_lines WHERE tenant_id=@TenantId AND product_id=@Id)",args,tx))
                    return new(CatalogIssue.UnitInUse);
            }
            if(input.CategoryId.HasValue && !await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.categories WHERE tenant_id=@TenantId AND id=@CategoryId AND (is_active OR NOT @IsActive))",args,tx))
                return new(CatalogIssue.InvalidCategory);
            if(!id.HasValue)
            {
                int? capacity=await c.ExecuteScalarAsync<int?>(Plan,args,tx);
                var limit=new PlanCapacity(capacity);
                if(!limit.IsConfigured) return new(CatalogIssue.Unavailable);
                var used=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products WHERE tenant_id=@TenantId",args,tx);
                if(!limit.CanAddProducts(used,1)) return new(CatalogIssue.Capacity);
                await c.ExecuteAsync("""
                    INSERT INTO Management.products(id,tenant_id,name,sku,category_id,unit_code,base_price,tax_percentage,is_active)
                    VALUES(@Id,@TenantId,@Name,@Sku,@CategoryId,@UnitCode,@BasePrice,@TaxPercentage,@IsActive)
                    """,args,tx);
            }
            else await c.ExecuteAsync("""
                UPDATE Management.products SET name=@Name,sku=@Sku,category_id=@CategoryId,unit_code=@UnitCode,
                    base_price=@BasePrice,tax_percentage=@TaxPercentage,is_active=@IsActive,catalog_version=catalog_version+1
                WHERE tenant_id=@TenantId AND id=@Id
                """,args,tx);
            await Audit(c,tx,tenantId,actor,id.HasValue?"UPDATE":"CREATE","product",actual);
            return new(CatalogIssue.None,actual);
        });
    }
    public Task<CatalogResult> SetProductStateAsync(Guid tenantId,Guid actor,Guid id,CatalogStateInput input) =>
        Write(tenantId,actor,async(c,tx)=>{
            var args=new { TenantId=tenantId,Id=id,input.IsActive,input.Version };
            var old=await c.QuerySingleOrDefaultAsync<ProductRow>(ProductFields+" WHERE p.tenant_id=@TenantId AND p.id=@Id",args,tx);
            if(old is null) return new(CatalogIssue.NotFound);
            if(old.Version!=input.Version) return new(CatalogIssue.Conflict);
            if(input.IsActive)
            {
                if(!CatalogValidation.Product(new(old.Name,old.Sku,old.CategoryId,old.UnitCode,old.BasePrice,old.TaxPercentage))) return new(CatalogIssue.Invalid);
                if(old.CategoryId.HasValue && !await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.categories WHERE tenant_id=@TenantId AND id=@CategoryId AND is_active)",new { TenantId=tenantId,old.CategoryId },tx))
                    return new(CatalogIssue.InvalidCategory);
            }
            await c.ExecuteAsync("UPDATE Management.products SET is_active=@IsActive,catalog_version=catalog_version+1 WHERE tenant_id=@TenantId AND id=@Id",args,tx);
            await Audit(c,tx,tenantId,actor,"UPDATE","product",id);
            return new(CatalogIssue.None,id);
        });

    private sealed record PresentationProduct(Guid Id,string Name,string? UnitCode,bool IsActive);
    public async Task<PresentationPage?> ListPresentationsAsync(Guid tenantId, Guid productId)
    {
        using var c=await factory.CreateConnectionAsync();
        var args=new {TenantId=tenantId,ProductId=productId};
        var product=await c.QuerySingleOrDefaultAsync<PresentationProduct>("""
            SELECT id AS Id,name AS Name,unit_code AS UnitCode,coalesce(is_active,false) AS IsActive
            FROM Management.products WHERE tenant_id=@TenantId AND id=@ProductId
            """,args);
        if(product is null) return null;
        var rows=(await c.QueryAsync<PresentationRow>("""
            SELECT id AS Id,name AS Name,unit_code AS UnitCode,base_quantity AS BaseQuantity,price AS Price,
                   barcode AS Barcode,is_active AS IsActive,version AS Version
            FROM Management.product_presentations WHERE tenant_id=@TenantId AND product_id=@ProductId ORDER BY name,id
            """,args)).ToArray();
        return new(product.Id,product.Name,product.UnitCode,product.IsActive,rows);
    }

    public Task<CatalogResult> SavePresentationAsync(Guid tenantId, Guid actor, Guid productId, Guid? id, PresentationInput input)
    {
        if(!CatalogValidation.Presentation(input)) return Task.FromResult(new CatalogResult(CatalogIssue.InvalidPresentation));
        return Write(tenantId,actor,async(c,tx)=>{
            var actual=id??Guid.NewGuid();
            var args=new {TenantId=tenantId,ProductId=productId,Id=actual,Name=input.Name!.Trim(),input.UnitCode,
                input.BaseQuantity,input.Price,Barcode=string.IsNullOrWhiteSpace(input.Barcode)?null:input.Barcode.Trim(),input.IsActive,input.Version};
            var product=await c.QuerySingleOrDefaultAsync<PresentationProduct>("""
                SELECT id AS Id,name AS Name,unit_code AS UnitCode,coalesce(is_active,false) AS IsActive
                FROM Management.products WHERE tenant_id=@TenantId AND id=@ProductId
                """,args,tx);
            if(product is null) return new(CatalogIssue.NotFound);
            if(input.IsActive && (!product.IsActive || product.UnitCode is null)) return new(CatalogIssue.ProductInactive);
            if(!StockQuantity.ValidFactor(input.BaseQuantity,product.UnitCode)&&input.IsActive) return new(CatalogIssue.InvalidPresentation);
            if(id.HasValue)
            {
                var old=await c.QuerySingleOrDefaultAsync<PresentationRow>("""
                    SELECT id AS Id,name AS Name,unit_code AS UnitCode,base_quantity AS BaseQuantity,price AS Price,
                           barcode AS Barcode,is_active AS IsActive,version AS Version FROM Management.product_presentations
                    WHERE tenant_id=@TenantId AND product_id=@ProductId AND id=@Id
                    """,args,tx);
                if(old is null) return new(CatalogIssue.NotFound);
                if(old.Version!=input.Version) return new(CatalogIssue.Conflict);
                // An unchanged invalid historical factor may be archived, never activated or introduced.
                if(!StockQuantity.ValidFactor(input.BaseQuantity,product.UnitCode)&&(input.IsActive||old.BaseQuantity!=input.BaseQuantity)) return new(CatalogIssue.InvalidPresentation);
                await c.ExecuteAsync("""
                    UPDATE Management.product_presentations SET name=@Name,unit_code=@UnitCode,base_quantity=@BaseQuantity,
                        price=@Price,barcode=@Barcode,is_active=@IsActive,version=version+1
                    WHERE tenant_id=@TenantId AND product_id=@ProductId AND id=@Id
                    """,args,tx);
            }
            else
            {
                if(!StockQuantity.ValidFactor(input.BaseQuantity,product.UnitCode)) return new(CatalogIssue.InvalidPresentation);
                if(await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.product_presentations WHERE tenant_id=@TenantId AND product_id=@ProductId",args,tx)>=100)
                    return new(CatalogIssue.PresentationLimit);
                await c.ExecuteAsync("""
                    INSERT INTO Management.product_presentations(id,tenant_id,product_id,name,unit_code,base_quantity,price,barcode,is_active)
                    VALUES(@Id,@TenantId,@ProductId,@Name,@UnitCode,@BaseQuantity,@Price,@Barcode,@IsActive)
                    """,args,tx);
            }
            await Audit(c,tx,tenantId,actor,id.HasValue?"UPDATE":"CREATE","product_presentation",actual);
            return new(CatalogIssue.None,actual);
        });
    }
}
