BEGIN;
-- Existing roles and memberships are preserved. Only newly provisioned roles get a template code.
ALTER TABLE Security.roles ADD COLUMN IF NOT EXISTS template_code varchar(40);
CREATE UNIQUE INDEX IF NOT EXISTS ux_roles_tenant_template ON Security.roles(tenant_id, template_code)
    WHERE template_code IS NOT NULL;
ALTER TABLE Security.user_invitations ADD COLUMN IF NOT EXISTS delivered_by_email boolean NOT NULL DEFAULT false;

-- Only permissions implemented by the current API. No business-module privileges are invented.
CREATE OR REPLACE FUNCTION Security.provision_standard_roles(p_tenant uuid) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    t record;
    role_id uuid;
BEGIN
    FOR t IN SELECT * FROM (VALUES
        ('administrator', 'CG:Administrator', 'Consulta el equipo y los roles. La administración sensible sigue reservada al propietario.', ARRAY['roles.read','users.read']::text[]),
        ('reader', 'CG:Reader', 'Consulta el catálogo de roles sin acceder a usuarios ni invitaciones.', ARRAY['roles.read']::text[]),
        ('employee', 'CG:Employee', 'Acceso básico a la empresa; sin permisos de administración.', ARRAY[]::text[])
    ) AS templates(code, name, description, permissions)
    LOOP
        INSERT INTO Security.roles(tenant_id, name, description, template_code)
        VALUES(p_tenant, t.name, t.description, t.code)
        ON CONFLICT (tenant_id, template_code) WHERE template_code IS NOT NULL DO NOTHING
        RETURNING id INTO role_id;
        IF role_id IS NOT NULL THEN
            INSERT INTO Security.role_permissions(role_id, permission_id)
            SELECT role_id, p.id FROM Security.permissions p WHERE p.code=ANY(t.permissions) AND p.is_active
            ON CONFLICT DO NOTHING;
        END IF;
    END LOOP;
END $$;

CREATE OR REPLACE FUNCTION Security.provision_standard_roles_on_tenant() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM Security.provision_standard_roles(NEW.id);
    RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS cg_provision_standard_roles ON Management.tenants;
CREATE TRIGGER cg_provision_standard_roles AFTER INSERT ON Management.tenants
    FOR EACH ROW EXECUTE FUNCTION Security.provision_standard_roles_on_tenant();

-- Backfill every existing tenant without promoting or replacing custom roles.
SELECT Security.provision_standard_roles(id) FROM Management.tenants;
COMMIT;
