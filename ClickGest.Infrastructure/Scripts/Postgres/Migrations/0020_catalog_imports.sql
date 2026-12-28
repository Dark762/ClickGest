CREATE TABLE Management.catalog_imports (
    tenant_id uuid NOT NULL REFERENCES Management.tenants(id) ON DELETE CASCADE,
    confirmation_id uuid NOT NULL,
    actor_id uuid NOT NULL REFERENCES Security.users(id),
    payload_hash varchar(64) NOT NULL,
    created_count integer NOT NULL CHECK(created_count>0),
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id,confirmation_id)
);
