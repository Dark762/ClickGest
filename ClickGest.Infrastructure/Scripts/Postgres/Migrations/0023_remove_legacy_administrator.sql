-- Migration is executed in the migrator transaction. Retire only the historical
-- system profile from 0014; never alter previously renamed custom roles.
LOCK TABLE Security.roles, Security.role_permissions, Security.permissions,
    Security.tenant_users, Security.tenant_user_additional_roles,
    Security.user_invitations, Security.user_sessions IN SHARE ROW EXCLUSIVE MODE;

DO $retire$
BEGIN
    IF EXISTS (
        SELECT 1 FROM Security.roles r
        WHERE r.name='CG:LegacyAdministrator' AND r.template_code IS NOT NULL
    ) THEN
        RAISE EXCEPTION '0023: historical role has unexpected standard template';
    END IF;

    -- These relations could not be created by the supported 0022 API. Abort
    -- instead of activating previously ineffective additional permissions.
    IF EXISTS (
        SELECT 1 FROM Security.tenant_user_additional_roles a
        JOIN Security.tenant_users m ON m.tenant_id=a.tenant_id AND m.user_id=a.user_id
        JOIN Security.roles r ON r.tenant_id=m.tenant_id AND (r.id=a.role_id OR r.id=m.role_id)
        WHERE r.name='CG:LegacyAdministrator'
    ) THEN
        RAISE EXCEPTION '0023: unexpected additional roles linked to historical role';
    END IF;

    -- Do not reactivate an inactive membership, or assign a reader with any
    -- active permission not already granted by the old primary role.
    IF EXISTS (
        SELECT 1 FROM Security.roles old
        WHERE old.name='CG:LegacyAdministrator'
          AND (EXISTS (SELECT 1 FROM Security.tenant_users m WHERE m.tenant_id=old.tenant_id AND m.role_id=old.id)
            OR EXISTS (SELECT 1 FROM Security.user_invitations i WHERE i.tenant_id=old.tenant_id AND i.role_id=old.id AND i.status_id='PENDING' AND i.expires_at>now()))
          AND (old.is_active IS DISTINCT FROM true OR NOT EXISTS (
              SELECT 1 FROM Security.roles reader
              WHERE reader.tenant_id=old.tenant_id AND reader.template_code='reader'
                AND reader.name='CG:Reader' AND reader.is_active
                AND NOT EXISTS (
                    SELECT 1 FROM Security.role_permissions rp
                    JOIN Security.permissions p ON p.id=rp.permission_id AND p.is_active
                    WHERE rp.role_id=reader.id AND NOT EXISTS (
                        SELECT 1 FROM Security.role_permissions op
                        WHERE op.role_id=old.id AND op.permission_id=rp.permission_id
                    )
                )
          ))
    ) THEN
        RAISE EXCEPTION '0023: review inactive historical assignments or non-equivalent reader permissions before retrying';
    END IF;
END $retire$;

-- Revoke only sessions belonging to affected company memberships.
UPDATE Security.user_sessions s SET revoked_at=now()
WHERE s.revoked_at IS NULL AND EXISTS (
    SELECT 1 FROM Security.tenant_users m
    JOIN Security.roles old ON old.id=m.role_id AND old.tenant_id=m.tenant_id
    WHERE old.name='CG:LegacyAdministrator' AND m.tenant_id=s.tenant_id AND m.user_id=s.user_id
);

-- No human actor: this is a system migration. Preserve original IDs in audit.
INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id,old_values,new_values)
SELECT m.tenant_id,NULL,'UPDATE','TenantUser',m.user_id,
       jsonb_build_object('RoleId',old.id,'RoleName',old.name),
       jsonb_build_object('RoleId',reader.id,'RoleName',reader.name,'Migration','0023')
FROM Security.tenant_users m
JOIN Security.roles old ON old.id=m.role_id AND old.tenant_id=m.tenant_id
JOIN Security.roles reader ON reader.tenant_id=m.tenant_id AND reader.template_code='reader'
WHERE old.name='CG:LegacyAdministrator';

UPDATE Security.tenant_users m SET role_id=reader.id
FROM Security.roles old, Security.roles reader
WHERE m.role_id=old.id AND m.tenant_id=old.tenant_id
  AND old.name='CG:LegacyAdministrator' AND reader.tenant_id=m.tenant_id AND reader.template_code='reader';

-- Only live pending invitations are reassigned; historic/expired invitations
-- retain status and original reference in audit, not a fictional new role.
INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id,old_values,new_values)
SELECT i.tenant_id,NULL,'UPDATE','Invitation',i.id,
       jsonb_build_object('RoleId',old.id,'RoleName',old.name,'Status',i.status_id),
       jsonb_build_object('RoleId',CASE WHEN i.status_id='PENDING' AND i.expires_at>now() THEN reader.id ELSE NULL END,
                          'Status',i.status_id,'Migration','0023')
FROM Security.user_invitations i
JOIN Security.roles old ON old.id=i.role_id AND old.tenant_id=i.tenant_id
LEFT JOIN Security.roles reader ON reader.tenant_id=i.tenant_id AND reader.template_code='reader'
WHERE old.name='CG:LegacyAdministrator';

UPDATE Security.user_invitations i SET role_id=reader.id
FROM Security.roles old, Security.roles reader
WHERE i.role_id=old.id AND i.tenant_id=old.tenant_id
  AND old.name='CG:LegacyAdministrator' AND reader.tenant_id=i.tenant_id AND reader.template_code='reader'
  AND i.status_id='PENDING' AND i.expires_at>now();

INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id,old_values,new_values)
SELECT old.tenant_id,NULL,'DELETE','Role',old.id,
       jsonb_build_object('Name',old.name,'Permissions',(
           SELECT COALESCE(jsonb_agg(p.code ORDER BY p.code),'[]'::jsonb)
           FROM Security.role_permissions rp JOIN Security.permissions p ON p.id=rp.permission_id WHERE rp.role_id=old.id
       )),
       jsonb_build_object('Migration','0023')
FROM Security.roles old WHERE old.name='CG:LegacyAdministrator';

DELETE FROM Security.roles WHERE name='CG:LegacyAdministrator' AND template_code IS NULL;

-- Keep the generic multi-role model, without special cases for retired profiles.
CREATE OR REPLACE FUNCTION Security.validate_additional_role() RETURNS trigger LANGUAGE plpgsql AS $role$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM Security.tenant_users m
        JOIN Security.roles primary_role ON primary_role.id=m.role_id AND primary_role.tenant_id=m.tenant_id AND primary_role.is_active
        JOIN Security.roles r ON r.id=NEW.role_id AND r.tenant_id=m.tenant_id AND r.is_active
        WHERE m.tenant_id=NEW.tenant_id AND m.user_id=NEW.user_id AND m.role_id<>NEW.role_id
          AND primary_role.name<>'Owner'
          AND primary_role.template_code IS DISTINCT FROM 'administrator'
          AND r.template_code IS NULL AND r.name<>'Owner'
    ) THEN
        RAISE EXCEPTION 'Invalid additional role' USING ERRCODE='23514';
    END IF;
    RETURN NEW;
END $role$;

CREATE OR REPLACE VIEW Security.effective_tenant_roles AS
SELECT m.tenant_id,m.user_id,m.role_id
FROM Security.tenant_users m
JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=m.tenant_id AND r.is_active
UNION
SELECT a.tenant_id,a.user_id,a.role_id
FROM Security.tenant_user_additional_roles a
JOIN Security.tenant_users m ON m.tenant_id=a.tenant_id AND m.user_id=a.user_id
JOIN Security.roles primary_role ON primary_role.id=m.role_id AND primary_role.tenant_id=m.tenant_id AND primary_role.is_active
JOIN Security.roles r ON r.id=a.role_id AND r.tenant_id=a.tenant_id AND r.is_active
WHERE primary_role.name<>'Owner'
  AND primary_role.template_code IS DISTINCT FROM 'administrator'
  AND r.template_code IS NULL AND r.name<>'Owner';
