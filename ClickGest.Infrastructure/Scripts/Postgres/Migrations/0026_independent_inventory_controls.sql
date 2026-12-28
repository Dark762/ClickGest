-- Independent business requirements for supplier lot code and expiration date.
-- Internal stock_lots.id and unique tenant/product/code/expiry identity remain unchanged.
-- No data rewrite: all previously valid configurations remain valid.
ALTER TABLE Management.inventory_settings DROP CONSTRAINT inventory_settings_check;
