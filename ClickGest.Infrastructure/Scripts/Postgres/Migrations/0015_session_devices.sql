-- Historical sessions remain unidentified; a refresh preserves the logical session identity.
ALTER TABLE Security.user_sessions
    ADD COLUMN IF NOT EXISTS session_family_id uuid,
    ADD COLUMN IF NOT EXISTS session_started_at timestamptz,
    ADD COLUMN IF NOT EXISTS client_platform varchar(16),
    ADD COLUMN IF NOT EXISTS client_os varchar(16),
    ADD COLUMN IF NOT EXISTS client_browser varchar(16),
    ADD COLUMN IF NOT EXISTS closed_by_user boolean NOT NULL DEFAULT false;
