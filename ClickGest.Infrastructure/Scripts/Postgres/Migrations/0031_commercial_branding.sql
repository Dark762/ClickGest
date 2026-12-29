CREATE TABLE Management.commercial_branding (
 tenant_id uuid PRIMARY KEY REFERENCES Management.tenants(id),
 logo_bytes bytea NOT NULL CHECK(octet_length(logo_bytes) BETWEEN 20 AND 524288),
 logo_width integer NOT NULL CHECK(logo_width BETWEEN 1 AND 1200),
 logo_height integer NOT NULL CHECK(logo_height BETWEEN 1 AND 1200)
);
ALTER TABLE Management.commercial_documents
 ADD COLUMN logo_bytes bytea,
 ADD COLUMN logo_width integer,
 ADD COLUMN logo_height integer,
 ADD CONSTRAINT cg_commercial_document_logo CHECK (
 (logo_bytes IS NULL AND logo_width IS NULL AND logo_height IS NULL) OR
 (logo_bytes IS NOT NULL AND octet_length(logo_bytes) BETWEEN 20 AND 524288 AND logo_width IS NOT NULL AND logo_width BETWEEN 1 AND 1200 AND logo_height IS NOT NULL AND logo_height BETWEEN 1 AND 1200)
 );
CREATE TABLE Management.inventory_alerts (
 tenant_id uuid NOT NULL REFERENCES Management.tenants(id),subject_id uuid NOT NULL,
 kind varchar(20) NOT NULL CHECK(kind IN ('ZERO_STOCK','EXPIRED','EXPIRING')),
 product_name text NOT NULL,expiry date,scan_id uuid NOT NULL,
 first_seen timestamptz NOT NULL DEFAULT now(),last_seen timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,subject_id,kind)
);
