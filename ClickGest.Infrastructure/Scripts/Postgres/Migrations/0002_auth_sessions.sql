-- Migration 0002: server-side authentication sessions.
-- Idempotent and non-destructive. Stores only the SHA-256 hash of the refresh token.
-- Rollback (manual, only if no active sessions must be preserved):
--   DROP TABLE IF EXISTS Security."user_sessions";

CREATE TABLE IF NOT EXISTS Security."user_sessions" (
    "id" UUID PRIMARY KEY,
    "user_id" UUID NOT NULL REFERENCES Security."users"("id") ON DELETE CASCADE,
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "refresh_token_hash" TEXT NOT NULL,
    "refresh_token_expires_at" TIMESTAMP WITH TIME ZONE NOT NULL,
    "created_at" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "revoked_at" TIMESTAMP WITH TIME ZONE,
    "replaced_by_session_id" UUID,
    "ip_address" VARCHAR(64),
    "user_agent" VARCHAR(512),
    CONSTRAINT "uq_user_sessions_refresh_hash" UNIQUE ("refresh_token_hash")
);

CREATE INDEX IF NOT EXISTS "ix_user_sessions_user"
    ON Security."user_sessions" ("user_id");

CREATE INDEX IF NOT EXISTS "ix_user_sessions_tenant"
    ON Security."user_sessions" ("tenant_id");

CREATE INDEX IF NOT EXISTS "ix_user_sessions_active"
    ON Security."user_sessions" ("user_id", "revoked_at");
