-- Non-fiscal counter sales; never invent a customer or tax identifier.
ALTER TABLE Management.commercial_orders ALTER COLUMN client_id DROP NOT NULL,
 ADD COLUMN external_document_reference varchar(150),
 ADD CONSTRAINT cg_counter_order_reference CHECK(client_id IS NOT NULL OR (external_document_reference IS NOT NULL AND btrim(external_document_reference)<>''));
ALTER TABLE Management.commercial_documents ADD COLUMN external_document_reference varchar(150);
ALTER TABLE Management.inventory_settings ADD COLUMN minimum_available numeric(18,3) NOT NULL DEFAULT 0 CHECK(minimum_available BETWEEN 0 AND 1000000000);
CREATE TABLE Management.inventory_alert_preferences (
 tenant_id uuid PRIMARY KEY REFERENCES Management.tenants(id),
 expiry_days int NOT NULL DEFAULT 30 CHECK(expiry_days BETWEEN 1 AND 365),
 email_enabled boolean NOT NULL DEFAULT false
);
ALTER TABLE Management.inventory_alerts DROP CONSTRAINT inventory_alerts_kind_check;
ALTER TABLE Management.inventory_alerts ADD CONSTRAINT inventory_alerts_kind_check CHECK(kind IN ('ZERO_STOCK','LOW_STOCK','EXPIRED','EXPIRING'));
-- One daily digest per tenant and verified authorised recipient. Claim lease and retry survive API restarts.
CREATE TABLE Management.inventory_alert_mail (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(),tenant_id uuid NOT NULL REFERENCES Management.tenants(id),
 user_id uuid NOT NULL REFERENCES Security.users(id),mail_day date NOT NULL,
 attempts int NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 5),
 next_attempt timestamptz NOT NULL DEFAULT now(),claim_id uuid,lease_until timestamptz,
 status varchar(12) NOT NULL DEFAULT 'PENDING' CHECK(status IN ('PENDING','SENT','FAILED','CANCELLED')),
 completed_at timestamptz,
 UNIQUE(tenant_id,user_id,mail_day)
);
CREATE INDEX ix_inventory_alert_mail_pending ON Management.inventory_alert_mail(next_attempt,id) WHERE status='PENDING';

CREATE VIEW Management.inventory_alert_recipients AS
 SELECT DISTINCT t.id AS tenant_id,u.id AS user_id,u.email,t.commercial_name
 FROM Management.inventory_alert_preferences ap
 JOIN Management.tenants t ON t.id=ap.tenant_id AND t.is_subscription_active
 JOIN Management.customers c ON c.id=t.customer_id AND c.is_active
 JOIN Management.subscription_plans p ON p.id=c.plan_id AND p.is_active
 JOIN Security.tenant_users m ON m.tenant_id=t.id
 JOIN Security.users u ON u.id=m.user_id AND u.is_active AND u.email_verified_at IS NOT NULL
 JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=t.id AND r.is_active
 WHERE ap.email_enabled AND (r.name='Owner' OR r.template_code='administrator')
 AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
 AND EXISTS(SELECT 1 FROM Security.effective_tenant_roles er JOIN Security.role_permissions rp ON rp.role_id=er.role_id
 JOIN Security.permissions pc ON pc.id=rp.permission_id AND pc.is_active AND pc.code='inventory.read'
 WHERE er.tenant_id=t.id AND er.user_id=u.id);
