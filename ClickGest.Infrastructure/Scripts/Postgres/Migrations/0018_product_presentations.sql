-- Commercial presentations never own inventory; conversion always refers to the base unit.
CREATE TABLE Management.product_presentations (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    product_id uuid NOT NULL,
    name varchar(100) NOT NULL CHECK (btrim(name) <> ''),
    unit_code varchar(12) NOT NULL CHECK (unit_code IN ('unit','box','pack','kg','l','m')),
    base_quantity numeric(18,6) NOT NULL CHECK (base_quantity > 0),
    price numeric(18,2) NOT NULL CHECK (price >= 0),
    barcode varchar(80),
    is_active boolean NOT NULL DEFAULT true,
    version bigint NOT NULL DEFAULT 1,
    CONSTRAINT fk_presentations_product_tenant FOREIGN KEY (product_id,tenant_id)
        REFERENCES Management.products(id,tenant_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_presentations_name ON Management.product_presentations(tenant_id,product_id,lower(btrim(name)));
CREATE UNIQUE INDEX ux_presentations_barcode ON Management.product_presentations(tenant_id,lower(btrim(barcode)))
    WHERE nullif(btrim(barcode),'') IS NOT NULL;
