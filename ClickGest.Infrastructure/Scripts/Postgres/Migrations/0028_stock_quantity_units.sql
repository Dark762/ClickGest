-- Extend the supported commercial units. Keep existing quantities and historical snapshots unchanged.
ALTER TABLE Management.product_presentations DROP CONSTRAINT product_presentations_unit_code_check;
ALTER TABLE Management.product_presentations ADD CONSTRAINT product_presentations_unit_code_check
    CHECK (unit_code IN ('unit','box','pack','bottle','pallet','kg','g','l','ml','m'));
