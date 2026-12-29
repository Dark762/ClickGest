-- Borradores privados por empresa y usuario. No crean reservas ni movimientos.
CREATE TABLE Management.commercial_order_drafts (
 id uuid NOT NULL, tenant_id uuid NOT NULL REFERENCES Management.tenants(id),
 actor_id uuid NOT NULL REFERENCES Security.users(id),
 client_id uuid, version integer NOT NULL CHECK(version>0),
 lines jsonb NOT NULL CHECK(jsonb_typeof(lines)='array' AND jsonb_array_length(lines)<=100),
 updated_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,id),
 FOREIGN KEY(client_id,tenant_id) REFERENCES Management.business_clients(id,tenant_id)
);
CREATE INDEX ix_order_drafts_actor ON Management.commercial_order_drafts(tenant_id,actor_id,updated_at DESC,id);
