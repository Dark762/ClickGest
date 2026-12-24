-- Migration 0007: enforce tenant consistency in the legacy commercial schema.
-- PostgreSQL 16+. Run after 0001-0006, with a backup and during a quiet window.
-- A single DO statement is atomic: inconsistent legacy references fail validation
-- without deleting or reassigning existing rows. Resolve those records explicitly.
DO $$
BEGIN
    ALTER TABLE Management.sale_items ADD COLUMN IF NOT EXISTS tenant_id UUID;
    UPDATE Management.sale_items AS item
       SET tenant_id = sale.tenant_id
      FROM Management.sales AS sale
     WHERE item.sale_id = sale.id AND item.tenant_id IS NULL;
    ALTER TABLE Management.sale_items ALTER COLUMN tenant_id SET NOT NULL;

    CREATE UNIQUE INDEX IF NOT EXISTS ux_categories_id_tenant ON Management.categories(id, tenant_id);
    CREATE UNIQUE INDEX IF NOT EXISTS ux_suppliers_id_tenant ON Management.suppliers(id, tenant_id);
    CREATE UNIQUE INDEX IF NOT EXISTS ux_business_clients_id_tenant ON Management.business_clients(id, tenant_id);
    CREATE UNIQUE INDEX IF NOT EXISTS ux_products_id_tenant ON Management.products(id, tenant_id);
    CREATE UNIQUE INDEX IF NOT EXISTS ux_sales_id_tenant ON Management.sales(id, tenant_id);

    -- Keep the original single-column foreign keys: their delete behavior is preserved.
    -- Composite keys additionally reject cross-company references, including direct SQL.
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'fk_products_category_tenant'
            AND conrelid = 'Management.products'::regclass
    ) THEN
        ALTER TABLE Management.products ADD CONSTRAINT fk_products_category_tenant
            FOREIGN KEY (category_id, tenant_id) REFERENCES Management.categories(id, tenant_id)
            ON DELETE SET NULL (category_id);
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'fk_products_supplier_tenant'
            AND conrelid = 'Management.products'::regclass
    ) THEN
        ALTER TABLE Management.products ADD CONSTRAINT fk_products_supplier_tenant
            FOREIGN KEY (supplier_id, tenant_id) REFERENCES Management.suppliers(id, tenant_id)
            ON DELETE SET NULL (supplier_id);
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'fk_sales_client_tenant'
            AND conrelid = 'Management.sales'::regclass
    ) THEN
        ALTER TABLE Management.sales ADD CONSTRAINT fk_sales_client_tenant
            FOREIGN KEY (business_client_id, tenant_id) REFERENCES Management.business_clients(id, tenant_id)
            ON DELETE NO ACTION;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'fk_sale_items_sale_tenant'
            AND conrelid = 'Management.sale_items'::regclass
    ) THEN
        ALTER TABLE Management.sale_items ADD CONSTRAINT fk_sale_items_sale_tenant
            FOREIGN KEY (sale_id, tenant_id) REFERENCES Management.sales(id, tenant_id)
            ON DELETE CASCADE;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'fk_sale_items_product_tenant'
            AND conrelid = 'Management.sale_items'::regclass
    ) THEN
        ALTER TABLE Management.sale_items ADD CONSTRAINT fk_sale_items_product_tenant
            FOREIGN KEY (product_id, tenant_id) REFERENCES Management.products(id, tenant_id)
            ON DELETE NO ACTION;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'fk_inventory_logs_product_tenant'
            AND conrelid = 'Management.inventory_logs'::regclass
    ) THEN
        ALTER TABLE Management.inventory_logs ADD CONSTRAINT fk_inventory_logs_product_tenant
            FOREIGN KEY (product_id, tenant_id) REFERENCES Management.products(id, tenant_id)
            ON DELETE CASCADE;
    END IF;

    CREATE INDEX IF NOT EXISTS ix_sale_items_tenant_id ON Management.sale_items(tenant_id);
END $$;
