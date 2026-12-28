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
    private static string? Clean(string? value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
    public async Task<PartyResult> SaveAsync(PartyKind kind,Guid tenantId,Guid actor,Guid? id,PartyInput input)
    {
        if(!PartyValidation.IsValid(input))return new(PartyIssue.Invalid);
        var (table,name,entity,permission)=Map(kind);
        using var c=await factory.CreateConnectionAsync();
        using var tx=c.BeginTransaction();
        var args=new {TenantId=tenantId,Actor=actor,Id=id??Guid.NewGuid(),Name=input.Name!.Trim(),DocumentTypeId=Clean(input.DocumentTypeId),
            TaxId=Clean(input.TaxId),ContactName=Clean(input.ContactName),Email=Clean(input.Email),Phone=Clean(input.Phone),Address=Clean(input.Address),
            input.IsActive,input.Version,Read=permission+".read",Manage=permission+".manage"};
        if(await c.ExecuteScalarAsync<Guid?>("SELECT c.id FROM Management.customers c JOIN Management.tenants t ON t.customer_id=c.id WHERE t.id=@TenantId FOR UPDATE OF c",args,tx) is null)return new(PartyIssue.Unavailable);
        if(await c.ExecuteScalarAsync<Guid?>("SELECT id FROM Management.tenants WHERE id=@TenantId FOR UPDATE",args,tx) is null)return new(PartyIssue.Unavailable);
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
               WHERE rp.role_id=r.id AND p.is_active AND p.code IN (@Read,@Manage))=2)
            """,args,tx))return new(PartyIssue.Unavailable);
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
