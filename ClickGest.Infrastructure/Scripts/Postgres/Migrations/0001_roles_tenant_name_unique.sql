-- Migration 0001: enforce unique role name per tenant.
-- Idempotent and non-destructive. Safe to run on an existing database.
-- Apply with:
--   psql "$CLICKGEST_CONNECTION" -f 0001_roles_tenant_name_unique.sql

CREATE UNIQUE INDEX IF NOT EXISTS ux_roles_tenant_name
    ON Security."roles" ("tenant_id", "name");
