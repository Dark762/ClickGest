BEGIN;
-- Keep one membership and primary role; additional roles never confer ownership
-- or management profiles. Composite references prevent cross-tenant assignment.
CREATE UNIQUE INDEX IF NOT EXISTS ux_tenant_users_tenant_user ON Security.tenant_users(tenant_id,user_id);
CREATE TABLE Security.tenant_user_additional_roles (
    tenant_id uuid NOT NULL,
    user_id uuid NOT NULL,
    role_id uuid NOT NULL,
    PRIMARY KEY (tenant_id,user_id,role_id),
    FOREIGN KEY (tenant_id,user_id) REFERENCES Security.tenant_users(tenant_id,user_id) ON DELETE CASCADE,
    FOREIGN KEY (role_id,tenant_id) REFERENCES Security.roles(id,tenant_id) ON DELETE RESTRICT
);
CREATE INDEX ix_additional_roles_role ON Security.tenant_user_additional_roles(tenant_id,role_id);
-- Additional roles cannot become a second administrative profile.
CREATE FUNCTION Security.validate_additional_role() RETURNS trigger LANGUAGE plpgsql AS $role$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM Security.tenant_users m
        JOIN Security.roles primary_role ON primary_role.id=m.role_id AND primary_role.tenant_id=m.tenant_id AND primary_role.is_active
        JOIN Security.roles r ON r.id=NEW.role_id AND r.tenant_id=m.tenant_id AND r.is_active
        WHERE m.tenant_id=NEW.tenant_id AND m.user_id=NEW.user_id AND m.role_id<>NEW.role_id
          AND primary_role.name NOT IN ('Owner','CG:LegacyAdministrator')
          AND primary_role.template_code IS DISTINCT FROM 'administrator'
          AND r.template_code IS NULL AND r.name NOT IN ('Owner','CG:LegacyAdministrator')
    ) THEN
        RAISE EXCEPTION 'Invalid additional role' USING ERRCODE='23514';
    END IF;
    RETURN NEW;
END $role$;
CREATE TRIGGER cg_validate_additional_role BEFORE INSERT OR UPDATE ON Security.tenant_user_additional_roles
FOR EACH ROW EXECUTE FUNCTION Security.validate_additional_role();

CREATE VIEW Security.effective_tenant_roles AS
SELECT m.tenant_id,m.user_id,m.role_id
FROM Security.tenant_users m
JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=m.tenant_id AND r.is_active
UNION
SELECT a.tenant_id,a.user_id,a.role_id
FROM Security.tenant_user_additional_roles a
JOIN Security.tenant_users m ON m.tenant_id=a.tenant_id AND m.user_id=a.user_id
JOIN Security.roles primary_role ON primary_role.id=m.role_id AND primary_role.tenant_id=m.tenant_id AND primary_role.is_active
JOIN Security.roles r ON r.id=a.role_id AND r.tenant_id=a.tenant_id AND r.is_active
WHERE primary_role.name NOT IN ('Owner','CG:LegacyAdministrator')
  AND primary_role.template_code IS DISTINCT FROM 'administrator'
  AND r.template_code IS NULL AND r.name NOT IN ('Owner','CG:LegacyAdministrator');
COMMIT;
