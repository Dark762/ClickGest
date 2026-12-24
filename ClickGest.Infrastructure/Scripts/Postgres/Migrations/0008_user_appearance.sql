-- Non-destructive, idempotent. Scope preference to membership and client platform.
CREATE TABLE IF NOT EXISTS Security.user_appearance (
    tenant_id uuid NOT NULL,
    user_id uuid NOT NULL,
    platform text NOT NULL CHECK (platform IN ('web', 'mobile', 'desktop')),
    mode text NOT NULL CHECK (mode IN ('light', 'dark', 'system')),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, user_id, platform),
    FOREIGN KEY (tenant_id, user_id)
        REFERENCES Security.tenant_users (tenant_id, user_id) ON DELETE CASCADE
);
