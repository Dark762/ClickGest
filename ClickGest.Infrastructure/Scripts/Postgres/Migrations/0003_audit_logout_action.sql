-- Migration 0003: audit action for logout.
-- Idempotent. Rollback (manual): delete the row only if no audit log references it.

INSERT INTO Security."audit_actions" ("id", "description", "severity_level")
VALUES ('LOGOUT', 'Cierre de sesion', 1)
ON CONFLICT ("id") DO NOTHING;
