CREATE TABLE Management.party_imports (
    tenant_id uuid NOT NULL REFERENCES Management.tenants(id) ON DELETE CASCADE,
    directory varchar(12) NOT NULL CHECK(directory IN ('clients','suppliers')),
    confirmation_id uuid NOT NULL,
    actor_id uuid NOT NULL REFERENCES Security.users(id),
    payload_hash varchar(64) NOT NULL,
    created_count integer NOT NULL CHECK(created_count>0),
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id,directory,confirmation_id)
);
