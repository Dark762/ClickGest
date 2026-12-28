-- Preserve historical contacts and existing foreign keys.
ALTER TABLE Management.business_clients
    ADD COLUMN document_type_id varchar(10) REFERENCES Management.document_types(id),
    ADD COLUMN contact_name varchar(150),
    ADD COLUMN email varchar(254),
    ADD COLUMN phone varchar(40),
    ADD COLUMN address varchar(300),
    ADD COLUMN version bigint NOT NULL DEFAULT 1;
CREATE INDEX ix_business_clients_directory ON Management.business_clients(tenant_id,is_active,full_name,id);
ALTER TABLE Management.suppliers
    ADD COLUMN document_type_id varchar(10) REFERENCES Management.document_types(id),
    ADD COLUMN contact_name varchar(150),
    ADD COLUMN email varchar(254),
    ADD COLUMN phone varchar(40),
    ADD COLUMN address varchar(300),
    ADD COLUMN version bigint NOT NULL DEFAULT 1;
CREATE INDEX ix_suppliers_directory ON Management.suppliers(tenant_id,is_active,company_name,id);
INSERT INTO Security.permissions(code,description) VALUES
 ('clients.read','Consultar clientes comerciales'),('clients.manage','Gestionar clientes comerciales'),
 ('suppliers.read','Consultar proveedores'),('suppliers.manage','Gestionar proveedores')
ON CONFLICT (code) DO NOTHING;
INSERT INTO Security.role_permissions(role_id,permission_id)
SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
WHERE (r.name='Owner' OR r.template_code='administrator') AND p.is_active
  AND p.code IN ('clients.read','clients.manage','suppliers.read','suppliers.manage')
ON CONFLICT DO NOTHING;
CREATE OR REPLACE FUNCTION Security.provision_standard_roles(p_tenant uuid) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    t record;
    role_id uuid;
BEGIN
    FOR t IN SELECT * FROM (VALUES
        ('administrator', 'CG:Administrator', 'Administra equipo, roles, catálogo, clientes, proveedores y configuración de la empresa. Propiedad y suscripción son independientes.', ARRAY['roles.read','users.read','roles.manage','users.manage','tenant.manage','catalog.read','catalog.manage','clients.read','clients.manage','suppliers.read','suppliers.manage']::text[]),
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
UPDATE Security.roles SET description='Administra equipo, roles, catálogo, clientes, proveedores y configuración de la empresa. Propiedad y suscripción son independientes.'
WHERE template_code='administrator';
