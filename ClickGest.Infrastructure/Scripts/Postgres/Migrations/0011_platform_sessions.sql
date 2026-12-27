-- Platform sessions are tenantless; existing tenant sessions remain unchanged.
-- No data is deleted; apply before deploying the new API.
BEGIN;
ALTER TABLE Security.user_sessions ALTER COLUMN tenant_id DROP NOT NULL;
ALTER TABLE Security.platform_audit ALTER COLUMN customer_id DROP NOT NULL;
ALTER TABLE Security.platform_audit ADD COLUMN IF NOT EXISTS session_id UUID;

CREATE TABLE IF NOT EXISTS Security.platform_user_appearance (
    user_id UUID NOT NULL REFERENCES Security.users(id) ON DELETE CASCADE,
    platform VARCHAR(10) NOT NULL CHECK (platform IN ('web','mobile','desktop')),
    mode VARCHAR(10) NOT NULL CHECK (mode IN ('light','dark','system')),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id,platform)
);
-- Serialize issuing tenantless sessions against operator removal.
CREATE OR REPLACE FUNCTION Security.require_platform_session_operator() RETURNS trigger
LANGUAGE plpgsql AS $platform$
BEGIN
    IF NEW.tenant_id IS NULL THEN
        PERFORM user_id FROM Security.platform_admins WHERE user_id=NEW.user_id FOR KEY SHARE;
        IF NOT FOUND THEN
            RAISE EXCEPTION 'Platform session requires a provisioned operator' USING ERRCODE='23514';
        END IF;
    END IF;
    RETURN NEW;
END;
$platform$;
DROP TRIGGER IF EXISTS trg_require_platform_session_operator ON Security.user_sessions;
CREATE TRIGGER trg_require_platform_session_operator BEFORE INSERT OR UPDATE OF tenant_id,user_id ON Security.user_sessions
FOR EACH ROW EXECUTE FUNCTION Security.require_platform_session_operator();

-- Revoking platform privileges immediately invalidates all platform sessions.
CREATE OR REPLACE FUNCTION Security.revoke_platform_sessions() RETURNS trigger
LANGUAGE plpgsql AS $platform$
BEGIN
    UPDATE Security.user_sessions SET revoked_at=now()
    WHERE user_id=OLD.user_id AND tenant_id IS NULL AND revoked_at IS NULL;
    RETURN OLD;
END;
$platform$;
DROP TRIGGER IF EXISTS trg_revoke_platform_sessions ON Security.platform_admins;
CREATE TRIGGER trg_revoke_platform_sessions AFTER DELETE ON Security.platform_admins
FOR EACH ROW EXECUTE FUNCTION Security.revoke_platform_sessions();
COMMIT;
