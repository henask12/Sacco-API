-- 01-database-security.sql
-- Run once per database (sacco_dev, sacco_test, production) as a superuser:
--   psql -U postgres -d sacco_dev -f db/setup/01-database-security.sql
-- Sets up:
--   * schema "sacco" owned by sacco_owner (all application tables live here)
--   * default privileges so sacco_app can use tables created later by migrations
--   * helper functions used by migrations:
--       sacco.current_tenant_id()           tenant of the current connection/transaction (NULL if not set)
--       sacco.enable_tenant_rls(table)      enable + force RLS with the tenant isolation policy
--       sacco.make_append_only(table)       forbid UPDATE/DELETE (journals, audit, security events)
-- See docs/04-architecture.md §4-5 and the multi-tenancy skill.

\set ON_ERROR_STOP on

CREATE EXTENSION IF NOT EXISTS btree_gist;   -- exclusion constraints for effective-dated versions

-- Lock down the public schema.
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

CREATE SCHEMA IF NOT EXISTS sacco AUTHORIZATION sacco_owner;
REVOKE ALL ON SCHEMA sacco FROM PUBLIC;
GRANT USAGE ON SCHEMA sacco TO sacco_app, sacco_system;

-- Tables, sequences and functions created later by sacco_owner (migrations) are usable by sacco_app.
ALTER DEFAULT PRIVILEGES FOR ROLE sacco_owner IN SCHEMA sacco
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO sacco_app, sacco_system;
ALTER DEFAULT PRIVILEGES FOR ROLE sacco_owner IN SCHEMA sacco
    GRANT USAGE, SELECT ON SEQUENCES TO sacco_app, sacco_system;
ALTER DEFAULT PRIVILEGES FOR ROLE sacco_owner IN SCHEMA sacco
    GRANT EXECUTE ON FUNCTIONS TO sacco_app;

-- Tenant of the current transaction. The application sets it per transaction with
-- set_config('app.tenant_id', <id>, true) — never per connection (ADR-022).
-- Returns NULL when not set or empty, so RLS policies fail closed instead of raising a cast error.
CREATE OR REPLACE FUNCTION sacco.current_tenant_id()
RETURNS uuid
LANGUAGE sql
STABLE
PARALLEL SAFE
AS $$
    SELECT NULLIF(current_setting('app.tenant_id', true), '')::uuid
$$;
ALTER FUNCTION sacco.current_tenant_id() OWNER TO sacco_owner;

-- Enable and FORCE row-level security on a tenant-owned table (must have a tenant_id uuid column).
-- FORCE makes the policy apply to the table owner too. The (SELECT ...) wrapper makes PostgreSQL
-- evaluate the tenant once per query instead of once per row.
CREATE OR REPLACE FUNCTION sacco.enable_tenant_rls(target regclass)
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_attribute
        WHERE attrelid = target AND attname = 'tenant_id' AND NOT attisdropped
    ) THEN
        RAISE EXCEPTION 'Table % has no tenant_id column', target;
    END IF;

    EXECUTE format('ALTER TABLE %s ENABLE ROW LEVEL SECURITY', target);
    EXECUTE format('ALTER TABLE %s FORCE ROW LEVEL SECURITY', target);
    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %s', target);
    EXECUTE format(
        'CREATE POLICY tenant_isolation ON %s
             USING (tenant_id = (SELECT sacco.current_tenant_id()))
             WITH CHECK (tenant_id = (SELECT sacco.current_tenant_id()))',
        target);
END;
$$;
ALTER FUNCTION sacco.enable_tenant_rls(regclass) OWNER TO sacco_owner;

-- Make a table append-only for the application: no UPDATE, no DELETE, no TRUNCATE.
CREATE OR REPLACE FUNCTION sacco.reject_modification()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    RAISE EXCEPTION 'Table %.% is append-only: % is not allowed',
        TG_TABLE_SCHEMA, TG_TABLE_NAME, TG_OP
        USING ERRCODE = 'insufficient_privilege';
END;
$$;
ALTER FUNCTION sacco.reject_modification() OWNER TO sacco_owner;

CREATE OR REPLACE FUNCTION sacco.make_append_only(target regclass)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    trigger_name text := 'append_only_guard';
BEGIN
    EXECUTE format('REVOKE UPDATE, DELETE, TRUNCATE ON %s FROM sacco_app, sacco_system', target);
    EXECUTE format('DROP TRIGGER IF EXISTS %I ON %s', trigger_name, target);
    EXECUTE format(
        'CREATE TRIGGER %I BEFORE UPDATE OR DELETE ON %s
             FOR EACH ROW EXECUTE FUNCTION sacco.reject_modification()',
        trigger_name, target);
END;
$$;
ALTER FUNCTION sacco.make_append_only(regclass) OWNER TO sacco_owner;

-- Only the owner (migrations) may call the DDL helpers.
REVOKE EXECUTE ON FUNCTION sacco.enable_tenant_rls(regclass) FROM PUBLIC, sacco_app;
REVOKE EXECUTE ON FUNCTION sacco.make_append_only(regclass) FROM PUBLIC, sacco_app;
GRANT EXECUTE ON FUNCTION sacco.current_tenant_id() TO sacco_app, sacco_system;
REVOKE EXECUTE ON FUNCTION sacco.enable_tenant_rls(regclass) FROM sacco_system;
REVOKE EXECUTE ON FUNCTION sacco.make_append_only(regclass) FROM sacco_system;
