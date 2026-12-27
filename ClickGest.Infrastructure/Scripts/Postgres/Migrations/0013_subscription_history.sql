-- Record confirmed plan/status changes; no payment is implied by these snapshots.
CREATE TABLE IF NOT EXISTS Management.subscription_history(
    id uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
    customer_id uuid NOT NULL REFERENCES Management.customers(id) ON DELETE CASCADE,
    actor_id uuid REFERENCES Security.users(id) ON DELETE SET NULL,
    plan_id varchar(20), status_id varchar(20), end_date timestamptz,
    is_active boolean NOT NULL, recorded_at timestamptz NOT NULL DEFAULT now(),
    event_kind text NOT NULL CHECK(event_kind IN ('baseline','created','changed'))
);
CREATE INDEX IF NOT EXISTS ix_subscription_history_customer ON Management.subscription_history(customer_id,recorded_at DESC);
INSERT INTO Management.subscription_history(customer_id,plan_id,status_id,end_date,is_active,event_kind)
SELECT c.id,c.plan_id,c.status_id,CASE WHEN c.status_id='trialing' THEN c.trial_end_date ELSE c.subscription_end_date END,
       COALESCE(c.is_active,false),'baseline'
FROM Management.customers c WHERE NOT EXISTS(SELECT 1 FROM Management.subscription_history h WHERE h.customer_id=c.id);
CREATE OR REPLACE FUNCTION Management.record_subscription_history() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
 IF TG_OP='UPDATE' THEN
   IF (OLD.plan_id,OLD.status_id,OLD.trial_end_date,OLD.subscription_end_date,OLD.is_active)
     IS NOT DISTINCT FROM (NEW.plan_id,NEW.status_id,NEW.trial_end_date,NEW.subscription_end_date,NEW.is_active) THEN
     RETURN NEW;
   END IF;
 END IF;
 INSERT INTO Management.subscription_history(customer_id,actor_id,plan_id,status_id,end_date,is_active,event_kind)
 VALUES(NEW.id,NULLIF(current_setting('clickgest.actor_id',true),'')::uuid,NEW.plan_id,NEW.status_id,
 CASE WHEN NEW.status_id='trialing' THEN NEW.trial_end_date ELSE NEW.subscription_end_date END,
 COALESCE(NEW.is_active,false),CASE WHEN TG_OP='INSERT' THEN 'created' ELSE 'changed' END);
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS cg_subscription_history ON Management.customers;
CREATE TRIGGER cg_subscription_history AFTER INSERT OR UPDATE OF plan_id,status_id,trial_end_date,subscription_end_date,is_active
ON Management.customers FOR EACH ROW EXECUTE FUNCTION Management.record_subscription_history();
