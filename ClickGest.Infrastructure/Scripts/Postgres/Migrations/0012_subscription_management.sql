-- Explicit contractual holder and auditable manual change requests.
BEGIN;
ALTER TABLE Management.customers ADD COLUMN IF NOT EXISTS billing_user_id UUID REFERENCES Security.users(id) ON DELETE SET NULL;
UPDATE Management.customers c SET billing_user_id=u.id
FROM Security.users u
WHERE c.billing_user_id IS NULL AND lower(btrim(u.email))=lower(btrim(c.contact_email))
AND EXISTS(SELECT 1 FROM Management.tenants t JOIN Security.tenant_users tu ON tu.tenant_id=t.id
JOIN Security.roles r ON r.id=tu.role_id AND r.tenant_id=t.id
WHERE t.customer_id=c.id AND tu.user_id=u.id AND r.name='Owner' AND r.is_active);
CREATE TABLE IF NOT EXISTS Management.subscription_change_requests (
 id UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
 customer_id UUID NOT NULL REFERENCES Management.customers(id),
 requested_by UUID NOT NULL REFERENCES Security.users(id),
 from_plan_id VARCHAR(20) REFERENCES Management.subscription_plans(id),
 target_plan_id VARCHAR(20) NOT NULL REFERENCES Management.subscription_plans(id),
 monthly_price NUMERIC(10,2) NOT NULL,
 status VARCHAR(10) NOT NULL DEFAULT 'PENDING' CHECK(status IN ('PENDING','APPROVED','REJECTED')),
 created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
 resolved_at TIMESTAMPTZ,
 resolved_by UUID REFERENCES Security.users(id),
 effective_end_date TIMESTAMPTZ
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_subscription_pending_customer ON Management.subscription_change_requests(customer_id) WHERE status='PENDING';
COMMIT;
