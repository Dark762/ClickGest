-- Preserve immutable originals and register independently numbered partial returns.
DROP INDEX Management.ux_document_return;
CREATE INDEX ix_document_returns ON Management.commercial_documents(tenant_id,original_id) WHERE original_id IS NOT NULL;

ALTER TABLE Management.commercial_collections DROP CONSTRAINT commercial_collections_amount_check;
ALTER TABLE Management.commercial_collections ADD COLUMN refund_document_id uuid;
ALTER TABLE Management.commercial_collections ADD CONSTRAINT fk_collection_refund_document
 FOREIGN KEY(refund_document_id,tenant_id) REFERENCES Management.commercial_documents(id,tenant_id);
ALTER TABLE Management.commercial_collections ADD CONSTRAINT ck_collection_amount_kind
 CHECK ((refund_document_id IS NULL AND amount>0) OR (refund_document_id IS NOT NULL AND amount<0));
CREATE UNIQUE INDEX ux_collection_refund_document ON Management.commercial_collections(tenant_id,refund_document_id) WHERE refund_document_id IS NOT NULL;

-- One balance per document; compensation rows are not receivables.
CREATE VIEW Management.commercial_document_balances AS
SELECT d.tenant_id,d.id AS document_id,
       CASE WHEN d.original_id IS NOT NULL THEN d.total ELSE d.total+coalesce(r.total,0) END AS total,
       coalesce(p.collected,0) AS collected,
       CASE WHEN d.original_id IS NOT NULL THEN 0 ELSE d.total+coalesce(r.total,0)-coalesce(p.collected,0) END AS pending,
       (d.original_id IS NOT NULL OR (coalesce(r.count,0)>0 AND coalesce(s.quantity,0)+coalesce(r.quantity,0)=0)) AS returned
FROM Management.commercial_documents d
LEFT JOIN LATERAL (
 SELECT sum(l.base_quantity) AS quantity FROM Management.commercial_document_lines l
 WHERE l.tenant_id=d.tenant_id AND l.document_id=d.id
) s ON true
LEFT JOIN LATERAL (
 SELECT count(*) AS count,sum(r.total) AS total,sum((SELECT sum(l.base_quantity) FROM Management.commercial_document_lines l
   WHERE l.tenant_id=r.tenant_id AND l.document_id=r.id)) AS quantity
 FROM Management.commercial_documents r WHERE r.tenant_id=d.tenant_id AND r.original_id=d.id
) r ON true
LEFT JOIN LATERAL (
 SELECT sum(amount) AS collected FROM Management.commercial_collections p WHERE p.tenant_id=d.tenant_id AND p.document_id=d.id
) p ON true;
