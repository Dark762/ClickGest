-- Default for new SQL sessions in this database only. No timestamp data is rewritten.
-- The migrator and application explicitly connect in UTC.
DO $$
BEGIN
    EXECUTE format('ALTER DATABASE %I SET TimeZone TO %L', current_database(), 'Europe/Madrid');
END;
$$;
