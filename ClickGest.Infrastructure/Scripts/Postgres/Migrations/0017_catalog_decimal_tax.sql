-- Preserve every historical integer, including NULL, without rewriting the value.
-- Application validation limits new rates to 0–100 with a maximum of two decimals.
-- Twelve digits of precision preserve the full legacy INT range during conversion.
ALTER TABLE Management.products
    ALTER COLUMN tax_percentage TYPE numeric(12,2)
    USING tax_percentage::numeric(12,2);
