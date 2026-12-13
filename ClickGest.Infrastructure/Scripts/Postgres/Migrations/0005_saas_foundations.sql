-- Existing case-insensitive collisions must be resolved by the operator, not deleted.
CREATE UNIQUE INDEX IF NOT EXISTS ux_users_email_normalized ON Security.users (lower(btrim(email)));
CREATE UNIQUE INDEX IF NOT EXISTS ux_customers_email_normalized ON Management.customers (lower(btrim(contact_email)));
INSERT INTO Security.permissions(code,description) VALUES
 ('roles.read','Consultar roles'),('roles.manage','Administrar roles'),
 ('users.read','Consultar miembros'),('users.manage','Administrar miembros'),
 ('tenant.manage','Administrar empresa') ON CONFLICT (code) DO NOTHING;
INSERT INTO Security.role_permissions(role_id,permission_id)
SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
WHERE r.name='Owner' AND p.code IN ('roles.read','roles.manage','users.read','users.manage','tenant.manage')
ON CONFLICT DO NOTHING;
-- Platform operators are explicitly provisioned by a database administrator, never by signup.
CREATE TABLE IF NOT EXISTS Security.platform_admins (
 user_id UUID PRIMARY KEY REFERENCES Security.users(id) ON DELETE CASCADE
);
CREATE TABLE IF NOT EXISTS Security.platform_audit (
 id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
 user_id UUID NOT NULL REFERENCES Security.users(id),
 customer_id UUID NOT NULL REFERENCES Management.customers(id),
 action VARCHAR(50) NOT NULL, created_at TIMESTAMPTZ NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_roles_id_tenant ON Security.roles(id,tenant_id);
DO $$ BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invitation_role_tenant'
    AND conrelid='Security.user_invitations'::regclass) THEN
  ALTER TABLE Security.user_invitations DROP CONSTRAINT IF EXISTS user_invitations_role_id_fkey;
  ALTER TABLE Security.user_invitations ADD CONSTRAINT fk_invitation_role_tenant
    FOREIGN KEY(role_id,tenant_id) REFERENCES Security.roles(id,tenant_id) ON DELETE SET NULL(role_id);
 END IF;
END $$;
