BEGIN;
CREATE TABLE IF NOT EXISTS Security.registration_requests (
 token_hash text PRIMARY KEY, email varchar(150) NOT NULL, password_hash text,
 created_at timestamptz NOT NULL DEFAULT now(), expires_at timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_registration_requests_email ON Security.registration_requests(email,created_at);
CREATE TABLE IF NOT EXISTS Security.onboarding_sessions (
 token_hash text PRIMARY KEY, user_id uuid NOT NULL REFERENCES Security.users(id) ON DELETE CASCADE,
 expires_at timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_onboarding_sessions_user ON Security.onboarding_sessions(user_id);
INSERT INTO Management.document_types (id,country_id,description) VALUES
 ('DNI','ES','Documento nacional de identidad'),('TIE','ES','Tarjeta de identidad de extranjero'),
 ('PASSPORT',NULL,'Pasaporte'),('OTHER',NULL,'Otro documento') ON CONFLICT (id) DO NOTHING;
COMMIT;
