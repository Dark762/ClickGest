ALTER TABLE Security.users ADD COLUMN IF NOT EXISTS email_verified_at TIMESTAMPTZ;
CREATE TABLE IF NOT EXISTS Security.account_tokens (
 id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
 user_id UUID NOT NULL REFERENCES Security.users(id) ON DELETE CASCADE,
 purpose VARCHAR(20) NOT NULL CHECK(purpose IN ('verify','reset')),
 token_hash TEXT NOT NULL UNIQUE,
 expires_at TIMESTAMPTZ NOT NULL,
 used_at TIMESTAMPTZ
);
CREATE INDEX IF NOT EXISTS ix_account_tokens_user ON Security.account_tokens(user_id,purpose);
CREATE TABLE IF NOT EXISTS Security.account_events (
 id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
 user_id UUID NOT NULL REFERENCES Security.users(id) ON DELETE CASCADE,
 action VARCHAR(30) NOT NULL, created_at TIMESTAMPTZ NOT NULL DEFAULT now()
);
