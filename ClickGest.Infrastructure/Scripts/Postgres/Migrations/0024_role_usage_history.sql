-- Permanent deletion is only safe if we can establish that a role was never used.
ALTER TABLE Security.roles ADD COLUMN has_usage_history boolean NOT NULL DEFAULT false;

-- Before 0022, some assignment audit events did not identify the old/new roles.
-- Preserve those roles conservatively, together with all known references.
UPDATE Security.roles r SET has_usage_history=true
WHERE r.template_code IS NULL AND r.name<>'Owner' AND (
    r.created_at IS NULL
    OR r.created_at < COALESCE((SELECT applied_at FROM Security.schema_migrations WHERE version='0022_member_roles.sql'),now())
    OR NOT EXISTS (
        SELECT 1 FROM Security.audit_logs l WHERE l.tenant_id=r.tenant_id
          AND l.entity_name='Role' AND l.entity_id=r.id AND l.action_id='CREATE'
          AND l.created_at >= COALESCE((SELECT applied_at FROM Security.schema_migrations WHERE version='0022_member_roles.sql'),now())
    )
    OR EXISTS(SELECT 1 FROM Security.tenant_users m WHERE m.tenant_id=r.tenant_id AND m.role_id=r.id)
    OR EXISTS(SELECT 1 FROM Security.tenant_user_additional_roles a WHERE a.tenant_id=r.tenant_id AND a.role_id=r.id)
    OR EXISTS(SELECT 1 FROM Security.user_invitations i WHERE i.tenant_id=r.tenant_id AND i.role_id=r.id)
    OR EXISTS(
        SELECT 1 FROM Security.audit_logs l WHERE l.tenant_id=r.tenant_id AND l.entity_name IN ('TenantUser','Invitation')
          AND (l.old_values @> jsonb_build_object('PrimaryRoleId',r.id)
               OR l.new_values @> jsonb_build_object('PrimaryRoleId',r.id)
               OR l.old_values @> jsonb_build_object('RoleId',r.id)
               OR l.new_values @> jsonb_build_object('RoleId',r.id)
               OR l.old_values @> jsonb_build_object('AdditionalRoleIds',jsonb_build_array(r.id))
               OR l.new_values @> jsonb_build_object('AdditionalRoleIds',jsonb_build_array(r.id)))
    )
);

-- Once observed, usage cannot be lost when membership/association is removed.
-- Every assignment path (including direct SQL with ordinary triggers enabled)
-- marks the referenced role in the same transaction.
CREATE FUNCTION Security.mark_role_usage() RETURNS trigger LANGUAGE plpgsql AS $usage$
BEGIN
    IF NEW.role_id IS NOT NULL THEN
        UPDATE Security.roles SET has_usage_history=true
        WHERE id=NEW.role_id AND tenant_id=NEW.tenant_id AND NOT has_usage_history;
    END IF;
    RETURN NEW;
END $usage$;
CREATE TRIGGER cg_mark_primary_role_usage AFTER INSERT OR UPDATE OF role_id ON Security.tenant_users
    FOR EACH ROW EXECUTE FUNCTION Security.mark_role_usage();
CREATE TRIGGER cg_mark_additional_role_usage AFTER INSERT OR UPDATE OF role_id ON Security.tenant_user_additional_roles
    FOR EACH ROW EXECUTE FUNCTION Security.mark_role_usage();
CREATE TRIGGER cg_mark_invited_role_usage AFTER INSERT OR UPDATE OF role_id ON Security.user_invitations
    FOR EACH ROW EXECUTE FUNCTION Security.mark_role_usage();
