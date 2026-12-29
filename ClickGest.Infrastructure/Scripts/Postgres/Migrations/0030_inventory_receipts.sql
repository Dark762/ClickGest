-- Recepciones con cabecera y líneas; los movimientos históricos permanecen intactos.
CREATE TABLE Management.inventory_receipts (
 id uuid NOT NULL, tenant_id uuid NOT NULL REFERENCES Management.tenants(id),
 actor_id uuid NOT NULL REFERENCES Security.users(id),
 supplier_id uuid, supplier_name varchar(200), reference varchar(180),
 status varchar(12) NOT NULL CHECK(status IN ('DRAFT','CONFIRMED')),
 version integer NOT NULL CHECK(version>0),
 lines jsonb NOT NULL CHECK(jsonb_typeof(lines)='array' AND jsonb_array_length(lines)<=100),
 allow_repeated_reference boolean NOT NULL DEFAULT false,
 updated_at timestamptz NOT NULL DEFAULT now(), confirmed_at timestamptz,
 PRIMARY KEY(tenant_id,id), FOREIGN KEY(supplier_id,tenant_id) REFERENCES Management.suppliers(id,tenant_id),
 CHECK((status='DRAFT' AND confirmed_at IS NULL) OR
       (status='CONFIRMED' AND confirmed_at IS NOT NULL AND supplier_id IS NOT NULL AND supplier_name IS NOT NULL AND jsonb_array_length(lines)>0))
);
CREATE INDEX ix_inventory_receipts_history ON Management.inventory_receipts(tenant_id,status,updated_at DESC,id);
CREATE INDEX ix_inventory_receipts_reference ON Management.inventory_receipts(tenant_id,supplier_id,lower(btrim(reference))) WHERE status='CONFIRMED' AND reference IS NOT NULL;
CREATE FUNCTION Management.reject_confirmed_receipt_mutation() RETURNS trigger LANGUAGE plpgsql AS $immutable$
BEGIN
 IF OLD.status='CONFIRMED' THEN RAISE EXCEPTION 'Confirmed receipts are immutable' USING ERRCODE='23514'; END IF;
 IF TG_OP='DELETE' THEN RETURN OLD; END IF;
 RETURN NEW;
END $immutable$;
CREATE TRIGGER cg_inventory_receipts_immutable BEFORE UPDATE OR DELETE ON Management.inventory_receipts
 FOR EACH ROW EXECUTE FUNCTION Management.reject_confirmed_receipt_mutation();
