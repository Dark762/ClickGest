-- Catalog metadata only. Preserve historical rows and financial/stock values.
-- Fail rather than merge or overwrite historical duplicates.
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM Management.products WHERE nullif(btrim(sku),'') IS NOT NULL
       GROUP BY tenant_id,lower(btrim(sku)) HAVING count(*)>1) THEN
        RAISE EXCEPTION 'Catalog migration: duplicate normalized SKU within tenant. Review historical rows before retrying.';
    END IF;
    IF EXISTS (SELECT 1 FROM Management.categories GROUP BY tenant_id,lower(btrim(name)) HAVING count(*)>1) THEN
        RAISE EXCEPTION 'Catalog migration: duplicate normalized category within tenant. Review historical rows before retrying.';
    END IF;
END $$;
CREATE UNIQUE INDEX ux_products_catalog_sku ON Management.products(tenant_id,lower(btrim(sku)))
    WHERE nullif(btrim(sku),'') IS NOT NULL;
CREATE UNIQUE INDEX ux_categories_catalog_name ON Management.categories(tenant_id,lower(btrim(name)));
ALTER TABLE Management.products ADD COLUMN unit_code varchar(12);
ALTER TABLE Management.products ADD COLUMN catalog_version bigint NOT NULL DEFAULT 1;
ALTER TABLE Management.categories ADD COLUMN catalog_version bigint NOT NULL DEFAULT 1;
CREATE INDEX ix_products_catalog_search ON Management.products(tenant_id,is_active,name,id);

INSERT INTO Security.permissions(code,description) VALUES
    ('catalog.read','Consultar productos y categorías'),
    ('catalog.manage','Gestionar productos y categorías')
ON CONFLICT (code) DO NOTHING;
INSERT INTO Security.role_permissions(role_id,permission_id)
SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
WHERE (r.name='Owner' OR r.template_code='administrator') AND p.is_active
  AND p.code IN ('catalog.read','catalog.manage')
ON CONFLICT DO NOTHING;

-- Newly provisioned administrator roles receive only implemented permissions.
CREATE OR REPLACE FUNCTION Security.provision_standard_roles(p_tenant uuid) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    t record;
    role_id uuid;
BEGIN
    FOR t IN SELECT * FROM (VALUES
        ('administrator', 'CG:Administrator', 'Administra equipo, roles, catálogo y configuración de la empresa. Propiedad y suscripción son independientes.', ARRAY['roles.read','users.read','roles.manage','users.manage','tenant.manage','catalog.read','catalog.manage']::text[]),
        ('reader', 'CG:Reader', 'Consulta el catálogo de roles sin acceder a usuarios ni invitaciones.', ARRAY['roles.read']::text[]),
        ('employee', 'CG:Employee', 'Acceso básico a la empresa; sin permisos de administración.', ARRAY[]::text[])
    ) AS templates(code, name, description, permissions)
    LOOP
        INSERT INTO Security.roles(tenant_id,name,description,template_code)
        VALUES(p_tenant,t.name,t.description,t.code)
        ON CONFLICT (tenant_id,template_code) WHERE template_code IS NOT NULL DO NOTHING
        RETURNING id INTO role_id;
        IF role_id IS NOT NULL THEN
            INSERT INTO Security.role_permissions(role_id,permission_id)
            SELECT role_id,p.id FROM Security.permissions p WHERE p.code=ANY(t.permissions) AND p.is_active
            ON CONFLICT DO NOTHING;
        END IF;
    END LOOP;
END $$;
UPDATE Security.roles SET description='Administra equipo, roles, catálogo y configuración de la empresa. Propiedad y suscripción son independientes.'
WHERE template_code='administrator';
