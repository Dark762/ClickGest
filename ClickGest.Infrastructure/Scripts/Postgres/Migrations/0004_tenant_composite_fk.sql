-- Migration 0004: prevent a TenantUser from referencing a role of another tenant.
-- PostgreSQL 15+ supports the column list in ON DELETE SET NULL, which keeps
-- tenant_id intact when a role is deleted.
-- Idempotent. Rollback (manual):
--   ALTER TABLE Security."tenant_users" DROP CONSTRAINT IF EXISTS "fk_tenant_users_role_tenant";
--   ALTER TABLE Security."tenant_users"
--       ADD CONSTRAINT "tenant_users_role_id_fkey"
--       FOREIGN KEY ("role_id") REFERENCES Security."roles"("id") ON DELETE SET NULL;
--   DROP INDEX IF EXISTS Security."ux_roles_id_tenant";

CREATE UNIQUE INDEX IF NOT EXISTS "ux_roles_id_tenant"
    ON Security."roles" ("id", "tenant_id");

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint
        WHERE conname = 'fk_tenant_users_role_tenant'
          AND conrelid = 'Security."tenant_users"'::regclass
    ) THEN
        ALTER TABLE Security."tenant_users"
            DROP CONSTRAINT IF EXISTS "tenant_users_role_id_fkey";

        ALTER TABLE Security."tenant_users"
            ADD CONSTRAINT "fk_tenant_users_role_tenant"
            FOREIGN KEY ("role_id", "tenant_id")
            REFERENCES Security."roles" ("id", "tenant_id")
            ON DELETE SET NULL ("role_id");
    END IF;
END $$;
