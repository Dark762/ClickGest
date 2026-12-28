-- Fase 02: operational stock and non-fiscal commercial flow. Historical sales/stock are not rewritten.
DO $preflight$
BEGIN
 IF EXISTS (SELECT 1 FROM Management.products WHERE current_stock<0 OR (current_stock>0 AND nullif(btrim(unit_code),'') IS NULL)) THEN
  RAISE EXCEPTION '0025: reconcile negative or unitless legacy stock before migration';
 END IF;
END $preflight$;

CREATE TABLE Management.warehouses (
 tenant_id uuid PRIMARY KEY REFERENCES Management.tenants(id), name varchar(100) NOT NULL DEFAULT 'Almacén principal'
);
INSERT INTO Management.warehouses(tenant_id) SELECT id FROM Management.tenants;
CREATE TABLE Management.inventory_settings (
 tenant_id uuid NOT NULL REFERENCES Management.tenants(id), product_id uuid NOT NULL,
 requires_lot boolean NOT NULL DEFAULT false, requires_expiry boolean NOT NULL DEFAULT false,
 PRIMARY KEY(tenant_id,product_id), FOREIGN KEY(product_id,tenant_id) REFERENCES Management.products(id,tenant_id),
 CHECK(NOT requires_expiry OR requires_lot)
);
CREATE TABLE Management.stock_lots (
 id uuid PRIMARY KEY DEFAULT uuid_generate_v4(), tenant_id uuid NOT NULL REFERENCES Management.warehouses(tenant_id),
 product_id uuid NOT NULL, lot_code varchar(100) NOT NULL DEFAULT '', expires_on date, blocked boolean NOT NULL DEFAULT false,
 on_hand numeric(24,6) NOT NULL DEFAULT 0 CHECK(on_hand>=0),
 reserved numeric(24,6) NOT NULL DEFAULT 0 CHECK(reserved>=0 AND reserved<=on_hand),
 created_at timestamptz NOT NULL DEFAULT now(),
 UNIQUE(id,tenant_id), FOREIGN KEY(product_id,tenant_id) REFERENCES Management.products(id,tenant_id),
 UNIQUE NULLS NOT DISTINCT(tenant_id,product_id,lot_code,expires_on)
);
CREATE INDEX ix_stock_lots_fefo ON Management.stock_lots(tenant_id,product_id,expires_on,created_at,id);
CREATE TABLE Management.stock_movements (
 id uuid PRIMARY KEY DEFAULT uuid_generate_v4(), tenant_id uuid NOT NULL REFERENCES Management.warehouses(tenant_id),
 lot_id uuid NOT NULL, actor_id uuid REFERENCES Security.users(id), kind varchar(20) NOT NULL,
 quantity numeric(24,6) NOT NULL CHECK(quantity<>0), reason varchar(250) NOT NULL,
 supplier_id uuid, reference_id uuid, created_at timestamptz NOT NULL DEFAULT now(),
 FOREIGN KEY(lot_id,tenant_id) REFERENCES Management.stock_lots(id,tenant_id),
 FOREIGN KEY(supplier_id,tenant_id) REFERENCES Management.suppliers(id,tenant_id)
);
CREATE INDEX ix_stock_movements_tenant ON Management.stock_movements(tenant_id,created_at DESC,id);
INSERT INTO Management.stock_lots(tenant_id,product_id,on_hand)
 SELECT tenant_id,id,current_stock FROM Management.products WHERE current_stock>0;
INSERT INTO Management.stock_movements(tenant_id,lot_id,kind,quantity,reason)
 SELECT tenant_id,id,'OPENING',on_hand,'Saldo inicial migrado de current_stock; sin lote histórico conocido'
 FROM Management.stock_lots WHERE on_hand>0;
COMMENT ON COLUMN Management.products.current_stock IS 'Legacy opening snapshot, no longer the operational stock source. See stock_lots / stock_movements.';
CREATE FUNCTION Management.reject_legacy_stock_write() RETURNS trigger LANGUAGE plpgsql AS $legacy$
BEGIN IF NEW.current_stock IS DISTINCT FROM OLD.current_stock THEN RAISE EXCEPTION 'Use the operational stock ledger' USING ERRCODE='23514'; END IF; RETURN NEW; END $legacy$;
CREATE TRIGGER cg_legacy_stock_readonly BEFORE UPDATE OF current_stock ON Management.products FOR EACH ROW EXECUTE FUNCTION Management.reject_legacy_stock_write();

CREATE TABLE Management.operation_receipts (
 tenant_id uuid NOT NULL REFERENCES Management.tenants(id), operation_id uuid NOT NULL, actor_id uuid NOT NULL REFERENCES Security.users(id),
 action varchar(30) NOT NULL, payload_hash varchar(64) NOT NULL, result_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,operation_id)
);
CREATE TABLE Management.commercial_orders (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL REFERENCES Management.tenants(id), client_id uuid NOT NULL,
 status varchar(20) NOT NULL CHECK(status IN ('RESERVED','PREPARED','PARTIAL','DELIVERED','CANCELLED')),
 created_at timestamptz NOT NULL DEFAULT now(), UNIQUE(id,tenant_id),
 FOREIGN KEY(client_id,tenant_id) REFERENCES Management.business_clients(id,tenant_id)
);
CREATE TABLE Management.commercial_order_lines (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, order_id uuid NOT NULL, product_id uuid NOT NULL,
 product_name varchar(200) NOT NULL, sku varchar(50), category_name varchar(200),
 unit_code varchar(12) NOT NULL, presentation_name varchar(100), factor numeric(18,6) NOT NULL CHECK(factor>0),
 quantity numeric(18,6) NOT NULL CHECK(quantity>0), delivered numeric(18,6) NOT NULL DEFAULT 0 CHECK(delivered>=0 AND delivered<=quantity),
 price numeric(18,2) NOT NULL CHECK(price>=0), discount numeric(5,2) NOT NULL CHECK(discount BETWEEN 0 AND 100),
 tax_rate numeric(5,2) NOT NULL CHECK(tax_rate BETWEEN 0 AND 100), surcharge_rate numeric(5,2) NOT NULL CHECK(surcharge_rate BETWEEN 0 AND 100),
 UNIQUE(id,tenant_id), FOREIGN KEY(order_id,tenant_id) REFERENCES Management.commercial_orders(id,tenant_id),
 FOREIGN KEY(product_id,tenant_id) REFERENCES Management.products(id,tenant_id)
);
CREATE TABLE Management.order_lot_allocations (
 tenant_id uuid NOT NULL, line_id uuid NOT NULL, lot_id uuid NOT NULL,
 reserved numeric(24,6) NOT NULL CHECK(reserved>=0),
 PRIMARY KEY(tenant_id,line_id,lot_id), FOREIGN KEY(line_id,tenant_id) REFERENCES Management.commercial_order_lines(id,tenant_id),
 FOREIGN KEY(lot_id,tenant_id) REFERENCES Management.stock_lots(id,tenant_id)
);
CREATE INDEX ix_orders_tenant ON Management.commercial_orders(tenant_id,created_at DESC,id);
CREATE TABLE Management.commercial_document_series (
 tenant_id uuid NOT NULL REFERENCES Management.tenants(id), series varchar(12) NOT NULL, year int NOT NULL,
 last_number int NOT NULL CHECK(last_number>0), PRIMARY KEY(tenant_id,series,year)
);
CREATE TABLE Management.commercial_documents (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL REFERENCES Management.tenants(id), order_id uuid NOT NULL,
 original_id uuid, series varchar(12) NOT NULL, year int NOT NULL, number int NOT NULL CHECK(number>0),
 issued_at timestamptz NOT NULL DEFAULT now(), issuer_name varchar(150) NOT NULL, issuer_tax_id varchar(20) NOT NULL,
 issuer_address varchar(400) NOT NULL, receiver_name varchar(150) NOT NULL, receiver_tax_id varchar(20) NOT NULL,
 receiver_address varchar(400) NOT NULL, net numeric(18,2) NOT NULL, tax numeric(18,2) NOT NULL,
 surcharge numeric(18,2) NOT NULL, total numeric(18,2) NOT NULL,
 UNIQUE(id,tenant_id), UNIQUE(tenant_id,series,year,number),
 FOREIGN KEY(order_id,tenant_id) REFERENCES Management.commercial_orders(id,tenant_id),
 FOREIGN KEY(original_id,tenant_id) REFERENCES Management.commercial_documents(id,tenant_id),
 CHECK(total=net+tax+surcharge)
);
CREATE TABLE Management.commercial_document_lines (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, document_id uuid NOT NULL, order_line_id uuid NOT NULL,
 product_name varchar(200) NOT NULL, sku varchar(50), category_name varchar(200), unit_code varchar(12) NOT NULL,
 presentation_name varchar(100),
 quantity numeric(24,6) NOT NULL CHECK(quantity<>0), base_quantity numeric(24,6) NOT NULL CHECK(base_quantity<>0),
 price numeric(18,2) NOT NULL, discount numeric(5,2) NOT NULL, tax_rate numeric(5,2) NOT NULL, surcharge_rate numeric(5,2) NOT NULL,
 net numeric(18,2) NOT NULL, tax numeric(18,2) NOT NULL, surcharge numeric(18,2) NOT NULL, total numeric(18,2) NOT NULL,
 UNIQUE(id,tenant_id), FOREIGN KEY(document_id,tenant_id) REFERENCES Management.commercial_documents(id,tenant_id),
 FOREIGN KEY(order_line_id,tenant_id) REFERENCES Management.commercial_order_lines(id,tenant_id),
 CHECK(total=net+tax+surcharge)
);
CREATE TABLE Management.commercial_document_lots (
 tenant_id uuid NOT NULL, document_line_id uuid NOT NULL, lot_id uuid NOT NULL,
 lot_code varchar(100) NOT NULL, expires_on date, base_quantity numeric(24,6) NOT NULL CHECK(base_quantity<>0),
 PRIMARY KEY(tenant_id,document_line_id,lot_id),
 FOREIGN KEY(document_line_id,tenant_id) REFERENCES Management.commercial_document_lines(id,tenant_id),
 FOREIGN KEY(lot_id,tenant_id) REFERENCES Management.stock_lots(id,tenant_id)
);
CREATE INDEX ix_documents_tenant ON Management.commercial_documents(tenant_id,issued_at DESC,id);
CREATE UNIQUE INDEX ux_document_return ON Management.commercial_documents(tenant_id,original_id) WHERE original_id IS NOT NULL;
CREATE TABLE Management.commercial_collections (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, document_id uuid NOT NULL, amount numeric(18,2) NOT NULL CHECK(amount>0),
 method varchar(20) NOT NULL CHECK(method IN ('CASH','CARD','TRANSFER','OTHER')), reference varchar(150),
 collected_at timestamptz NOT NULL DEFAULT now(), actor_id uuid NOT NULL REFERENCES Security.users(id),
 FOREIGN KEY(document_id,tenant_id) REFERENCES Management.commercial_documents(id,tenant_id)
);
CREATE INDEX ix_collections_document ON Management.commercial_collections(tenant_id,document_id);
-- Immutable confirmed commercial documents; returns are independent linked documents.
CREATE FUNCTION Management.reject_commercial_mutation() RETURNS trigger LANGUAGE plpgsql AS $immutable$
BEGIN RAISE EXCEPTION 'Confirmed commercial records are immutable' USING ERRCODE='23514'; END $immutable$;
CREATE TRIGGER cg_documents_immutable BEFORE UPDATE OR DELETE ON Management.commercial_documents FOR EACH ROW EXECUTE FUNCTION Management.reject_commercial_mutation();
CREATE TRIGGER cg_document_lines_immutable BEFORE UPDATE OR DELETE ON Management.commercial_document_lines FOR EACH ROW EXECUTE FUNCTION Management.reject_commercial_mutation();
CREATE TRIGGER cg_document_lots_immutable BEFORE UPDATE OR DELETE ON Management.commercial_document_lots FOR EACH ROW EXECUTE FUNCTION Management.reject_commercial_mutation();
CREATE TRIGGER cg_stock_movements_immutable BEFORE UPDATE OR DELETE ON Management.stock_movements FOR EACH ROW EXECUTE FUNCTION Management.reject_commercial_mutation();
CREATE TRIGGER cg_collections_immutable BEFORE UPDATE OR DELETE ON Management.commercial_collections FOR EACH ROW EXECUTE FUNCTION Management.reject_commercial_mutation();

INSERT INTO Security.permissions(code,description) VALUES
 ('inventory.read','Consultar inventario'),('inventory.manage','Gestionar inventario'),
 ('orders.read','Consultar pedidos'),('orders.manage','Gestionar pedidos'),
 ('delivery_notes.read','Consultar albaranes'),('delivery_notes.manage','Confirmar entregas y albaranes'),
 ('collections.read','Consultar cobros'),('collections.manage','Registrar cobros'),
 ('reports.read','Consultar indicadores'),('reports.export','Exportar operaciones')
ON CONFLICT(code) DO NOTHING;
INSERT INTO Security.role_permissions(role_id,permission_id)
 SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
 WHERE (r.name='Owner' OR r.template_code='administrator') AND p.is_active
 AND p.code IN ('inventory.read','inventory.manage','orders.read','orders.manage','delivery_notes.read','delivery_notes.manage','collections.read','collections.manage','reports.read','reports.export')
 ON CONFLICT DO NOTHING;
-- Existing provisioning remains authoritative for previous standard permissions.
ALTER FUNCTION Security.provision_standard_roles(uuid) RENAME TO provision_standard_roles_before_0025;
CREATE FUNCTION Security.provision_standard_roles(p_tenant uuid) RETURNS void LANGUAGE plpgsql AS $roles$
BEGIN
 PERFORM Security.provision_standard_roles_before_0025(p_tenant);
 INSERT INTO Security.role_permissions(role_id,permission_id)
 SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
 WHERE r.tenant_id=p_tenant AND r.template_code='administrator' AND p.is_active
 AND p.code IN ('inventory.read','inventory.manage','orders.read','orders.manage','delivery_notes.read','delivery_notes.manage','collections.read','collections.manage','reports.read','reports.export')
 ON CONFLICT DO NOTHING;
END $roles$;
