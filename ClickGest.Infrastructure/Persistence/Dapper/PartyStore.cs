using System.Data;
using ClickGest.Application.Features.Parties;
using ClickGest.Shared.Abstractions;
using Dapper;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class PartyStore(IDbConnectionFactory factory):IPartyStore
{
    // SQL identifiers originate exclusively from these fixed mappings.
    private static (string Table,string Name,string Entity,string Permission) Map(PartyKind kind)=>kind switch
    {
        PartyKind.Clients=>("Management.business_clients","full_name","business_client","clients"),
        PartyKind.Suppliers=>("Management.suppliers","company_name","supplier","suppliers"),
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };
    public async Task<PartyPage> ListAsync(PartyKind kind,Guid tenantId,string search,string state,int offset,int limit)
    {
        var (table,name,_,_)=Map(kind);
        using var c=await factory.CreateConnectionAsync();
        var args=new {TenantId=tenantId,Search=search,State=state,Offset=offset,Limit=limit};
        var filter=$" WHERE tenant_id=@TenantId AND (@State='all' OR coalesce(is_active,false)=(@State='active')) AND (@Search='' OR strpos(lower({name}),lower(@Search))>0 OR strpos(lower(coalesce(tax_id,'')),lower(@Search))>0 OR strpos(lower(coalesce(email,'')),lower(@Search))>0)";
        var rows=(await c.QueryAsync<PartyRow>($"SELECT id AS Id,{name} AS Name,document_type_id AS DocumentTypeId,tax_id AS TaxId,contact_name AS ContactName,email AS Email,phone AS Phone,address AS Address,coalesce(is_active,false) AS IsActive,version AS Version FROM {table}"+filter+$" ORDER BY {name},id LIMIT @Limit OFFSET @Offset",args)).ToArray();
        var total=await c.ExecuteScalarAsync<int>($"SELECT count(*)::int FROM {table}"+filter,args);
        var types=(await c.QueryAsync<DocumentType>("SELECT id AS Id,description AS Description FROM Management.document_types ORDER BY description,id")).ToArray();
        return new(rows,types,total);
    }
    private static async Task<DocumentType[]> ImportDocumentTypes(IDbConnection c,IDbTransaction tx)=>
        (await c.QueryAsync<DocumentType>("SELECT id AS Id,description AS Description FROM Management.document_types ORDER BY description,id",transaction:tx)).ToArray();
    private static async Task<PartyImportPreview> ValidateImport(IDbConnection c,IDbTransaction tx,PartyKind kind,Guid tenantId,PartyImportPreview parsed)
    {
        if(!parsed.CanConfirm)return parsed;
        var (table,_,_,_)=Map(kind);
        var types=(await c.QueryAsync<string>("SELECT id FROM Management.document_types",transaction:tx)).ToHashSet(StringComparer.Ordinal);
        var rows=new List<PartyImportLine>();
        foreach(var row in parsed.Rows)
        {
            var input=row.Input!;var errors=row.Errors.ToList();
            if(input.DocumentTypeId is not null&&!types.Contains(input.DocumentTypeId))errors.Add("Tipo de documento no disponible.");
            if(input.TaxId is not null&&await c.ExecuteScalarAsync<bool>($"SELECT EXISTS(SELECT 1 FROM {table} WHERE tenant_id=@TenantId AND lower(btrim(tax_id))=lower(@TaxId) AND document_type_id IS NOT DISTINCT FROM @DocumentTypeId)",new {TenantId=tenantId,input.TaxId,input.DocumentTypeId},tx))
                errors.Add("Documento ya registrado en este directorio.");
            rows.Add(row with {Errors=errors.ToArray()});
        }
        return parsed with {Rows=rows.ToArray()};
    }
    public async Task<PartyImportPreview?> PreviewAsync(PartyKind kind,Guid tenantId,Guid actor,string? csv)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        if(!await LockAndAuthorize(c,tx,tenantId,actor,Map(kind).Permission))return null;
        return await ValidateImport(c,tx,kind,tenantId,PartyCsv.Parse(csv,await ImportDocumentTypes(c,tx)));
    }
    private sealed record Receipt(Guid ActorId,string Hash,int Count);
    public async Task<PartyImportResult?> ConfirmAsync(PartyKind kind,Guid tenantId,Guid actor,PartyImportRequest input)
    {
        var (table,name,entity,permission)=Map(kind);
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        if(!await LockAndAuthorize(c,tx,tenantId,actor,permission))return null;
        var parsed=PartyCsv.Parse(input.Csv,await ImportDocumentTypes(c,tx));
        if(input.ConfirmationId is null||input.ConfirmationId==Guid.Empty||parsed.Hash!=input.PreviewHash)return new(parsed with {Errors=["La confirmación no coincide con la previsualización."]},0);
        var args=new {TenantId=tenantId,Directory=permission,ConfirmationId=input.ConfirmationId,Actor=actor};
        var receipt=await c.QuerySingleOrDefaultAsync<Receipt>("SELECT actor_id AS ActorId,payload_hash AS Hash,created_count AS Count FROM Management.party_imports WHERE tenant_id=@TenantId AND directory=@Directory AND confirmation_id=@ConfirmationId",args,tx);
        if(receipt is not null)return receipt.ActorId==actor&&receipt.Hash==parsed.Hash?new(parsed,receipt.Count,true):new(parsed with {Errors=["Identificador de confirmación ya utilizado."]},0);
        var preview=await ValidateImport(c,tx,kind,tenantId,parsed);
        if(!preview.CanConfirm)return new(preview,0);
        foreach(var row in preview.Rows)
        {
            var x=row.Input!;var id=Guid.NewGuid();
            // The common tenant lock prevents concurrent application writes.
            // Recheck each document against inserted rows using database collation.
            if(x.TaxId is not null&&await c.ExecuteScalarAsync<bool>($"SELECT EXISTS(SELECT 1 FROM {table} WHERE tenant_id=@TenantId AND lower(btrim(tax_id))=lower(@TaxId) AND document_type_id IS NOT DISTINCT FROM @DocumentTypeId)",new {TenantId=tenantId,x.TaxId,x.DocumentTypeId},tx))
                return new(preview with {Errors=[$"Documento repetido en fila {row.Row}. No se registró ninguna ficha."]},0);
            await c.ExecuteAsync($"INSERT INTO {table}(id,tenant_id,{name},document_type_id,tax_id,contact_name,email,phone,address,is_active) VALUES(@Id,@TenantId,@Name,@DocumentTypeId,@TaxId,@ContactName,@Email,@Phone,@Address,@IsActive)",
                new {Id=id,TenantId=tenantId,x.Name,x.DocumentTypeId,x.TaxId,x.ContactName,x.Email,x.Phone,x.Address,x.IsActive},tx);
            await c.ExecuteAsync("INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id) VALUES(@TenantId,@Actor,'CREATE',@Entity,@Id)",new {TenantId=tenantId,Actor=actor,Entity=entity,Id=id},tx);
        }
        await c.ExecuteAsync("INSERT INTO Management.party_imports(tenant_id,directory,confirmation_id,actor_id,payload_hash,created_count) VALUES(@TenantId,@Directory,@ConfirmationId,@Actor,@Hash,@Count)",
            new {TenantId=tenantId,args.Directory,args.ConfirmationId,Actor=actor,parsed.Hash,Count=preview.Rows.Length},tx);
        tx.Commit();return new(preview,preview.Rows.Length);
    }
    private static string? Clean(string? value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
    private static async Task<bool> LockAndAuthorize(IDbConnection c,IDbTransaction tx,Guid tenantId,Guid actor,string permission)
    {
        var args=new {TenantId=tenantId,Actor=actor,Read=permission+".read",Manage=permission+".manage"};
        if(await c.ExecuteScalarAsync<Guid?>("SELECT c.id FROM Management.customers c JOIN Management.tenants t ON t.customer_id=c.id WHERE t.id=@TenantId FOR UPDATE OF c",args,tx) is null)return false;
        if(await c.ExecuteScalarAsync<Guid?>("SELECT id FROM Management.tenants WHERE id=@TenantId FOR UPDATE",args,tx) is null)return false;
        if(!await c.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM Security.tenant_users m
            JOIN Security.users u ON u.id=m.user_id AND u.is_active
            JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=m.tenant_id AND r.is_active
            JOIN Management.tenants t ON t.id=m.tenant_id AND t.is_subscription_active
            JOIN Management.customers c ON c.id=t.customer_id AND c.is_active
            JOIN Management.subscription_plans plan ON plan.id=c.plan_id AND plan.is_active
            WHERE m.tenant_id=@TenantId AND m.user_id=@Actor
            AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
            AND (SELECT count(DISTINCT p.code) FROM Security.role_permissions rp JOIN Security.permissions p ON p.id=rp.permission_id
               WHERE rp.role_id IN (SELECT er.role_id FROM Security.effective_tenant_roles er WHERE er.tenant_id=m.tenant_id AND er.user_id=m.user_id) AND p.is_active AND p.code IN (@Read,@Manage))=2)
            """,args,tx))return false;
        return true;
    }
    public async Task<PartyResult> SaveAsync(PartyKind kind,Guid tenantId,Guid actor,Guid? id,PartyInput input)
    {
        if(!PartyValidation.IsValid(input))return new(PartyIssue.Invalid);
        var (table,name,entity,permission)=Map(kind);
        using var c=await factory.CreateConnectionAsync();
        using var tx=c.BeginTransaction();
        var args=new {TenantId=tenantId,Actor=actor,Id=id??Guid.NewGuid(),Name=input.Name!.Trim(),DocumentTypeId=Clean(input.DocumentTypeId),
            TaxId=Clean(input.TaxId),ContactName=Clean(input.ContactName),Email=Clean(input.Email),Phone=Clean(input.Phone),Address=Clean(input.Address),
            input.IsActive,input.Version,Read=permission+".read",Manage=permission+".manage"};
        if(!await LockAndAuthorize(c,tx,tenantId,actor,permission))return new(PartyIssue.Unavailable);
        if(id.HasValue)
        {
            var version=await c.ExecuteScalarAsync<long?>($"SELECT version FROM {table} WHERE id=@Id AND tenant_id=@TenantId",args,tx);
            if(version is null)return new(PartyIssue.NotFound);
            if(version!=input.Version)return new(PartyIssue.Conflict);
        }
        if(args.DocumentTypeId is not null&&!await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.document_types WHERE id=@DocumentTypeId)",args,tx))
            return new(PartyIssue.Invalid);
        // Existing duplicates are not silently merged; matching new documents are rejected per directory and tenant.
        if(args.TaxId is not null&&await c.ExecuteScalarAsync<bool>($"SELECT EXISTS(SELECT 1 FROM {table} WHERE tenant_id=@TenantId AND id<>@Id AND lower(btrim(tax_id))=lower(@TaxId) AND document_type_id IS NOT DISTINCT FROM @DocumentTypeId)",args,tx))
            return new(PartyIssue.Duplicate);
        if(id.HasValue)
            await c.ExecuteAsync($"UPDATE {table} SET {name}=@Name,document_type_id=@DocumentTypeId,tax_id=@TaxId,contact_name=@ContactName,email=@Email,phone=@Phone,address=@Address,is_active=@IsActive,version=version+1 WHERE tenant_id=@TenantId AND id=@Id",args,tx);
        else
            await c.ExecuteAsync($"INSERT INTO {table}(id,tenant_id,{name},document_type_id,tax_id,contact_name,email,phone,address,is_active) VALUES(@Id,@TenantId,@Name,@DocumentTypeId,@TaxId,@ContactName,@Email,@Phone,@Address,@IsActive)",args,tx);
        await c.ExecuteAsync("INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id) VALUES(@TenantId,@Actor,@Action,@Entity,@Id)",new {TenantId=tenantId,Actor=actor,Action=id.HasValue?"UPDATE":"CREATE",Entity=entity,args.Id},tx);
        tx.Commit();return new(PartyIssue.None,args.Id);
    }
}
