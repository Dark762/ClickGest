CREATE TABLE Security.ownership_transfers (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL REFERENCES Management.tenants(id) ON DELETE CASCADE,
    owner_id uuid NOT NULL REFERENCES Security.users(id),
    recipient_id uuid NOT NULL REFERENCES Security.users(id),
    token_hash varchar(64) NOT NULL UNIQUE,
    created_at timestamptz NOT NULL DEFAULT now(),
    expires_at timestamptz NOT NULL,
    status varchar(12) NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING','ACCEPTED','CANCELED')),
    resolved_at timestamptz,
    CHECK (owner_id <> recipient_id)
);
CREATE UNIQUE INDEX ux_ownership_pending ON Security.ownership_transfers(tenant_id) WHERE status='PENDING';
-- Preserve existing read-only administrators as a custom role so migration does not silently elevate them.
INSERT INTO Security.roles(tenant_id,name,description,is_active)
SELECT tenant_id,'CG:LegacyAdministrator','Acceso anterior: consulta de equipo y roles. El propietario puede asignar el nuevo perfil Administrador.',is_active
FROM Security.roles r WHERE template_code='administrator' AND (EXISTS(SELECT 1 FROM Security.tenant_users m WHERE m.role_id=r.id AND m.tenant_id=r.tenant_id) OR EXISTS(SELECT 1 FROM Security.user_invitations i WHERE i.role_id=r.id AND i.tenant_id=r.tenant_id AND i.status_id='PENDING'))
ON CONFLICT (tenant_id,name) DO NOTHING;
INSERT INTO Security.role_permissions(role_id,permission_id)
SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
WHERE r.name='CG:LegacyAdministrator' AND p.code IN ('roles.read','users.read') AND p.is_active
ON CONFLICT DO NOTHING;
UPDATE Security.user_sessions s SET revoked_at=now()
WHERE s.revoked_at IS NULL AND EXISTS (
 SELECT 1 FROM Security.tenant_users m JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=m.tenant_id
 WHERE m.tenant_id=s.tenant_id AND m.user_id=s.user_id AND r.template_code='administrator'
);
UPDATE Security.tenant_users m SET role_id=legacy.id
FROM Security.roles r,Security.roles legacy WHERE r.id=m.role_id AND r.tenant_id=m.tenant_id
 AND r.template_code='administrator' AND legacy.tenant_id=m.tenant_id AND legacy.name='CG:LegacyAdministrator';
UPDATE Security.user_invitations i SET role_id=legacy.id
FROM Security.roles r,Security.roles legacy WHERE r.id=i.role_id AND r.tenant_id=i.tenant_id
 AND r.template_code='administrator' AND legacy.tenant_id=i.tenant_id AND legacy.name='CG:LegacyAdministrator' AND i.status_id='PENDING';
UPDATE Security.roles SET description='Administra el equipo, roles personalizados y configuración de la empresa. Propiedad y suscripción son independientes.'
WHERE template_code='administrator';
INSERT INTO Security.role_permissions(role_id,permission_id)
SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
WHERE r.template_code='administrator' AND p.is_active AND p.code IN ('roles.read','users.read','roles.manage','users.manage','tenant.manage')
ON CONFLICT DO NOTHING;
CREATE OR REPLACE FUNCTION Security.provision_standard_roles(p_tenant uuid) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    t record;
    role_id uuid;
BEGIN
    FOR t IN SELECT * FROM (VALUES
        ('administrator', 'CG:Administrator', 'Administra el equipo, roles personalizados y configuración de la empresa. Propiedad y suscripción son independientes.', ARRAY['roles.read','users.read','roles.manage','users.manage','tenant.manage']::text[]),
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

