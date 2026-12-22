-- rls-isolation-test.sql
-- Proves the tenant isolation and append-only rules work at the database level.
-- Run against sacco_test after 00 and 01 setup scripts, as a superuser:
--   psql -U postgres -d sacco_test -f db/tests/rls-isolation-test.sql
-- Exits with an error on the first failed check; prints "ALL RLS CHECKS PASSED" at the end.

\set ON_ERROR_STOP on
\set tenant_a '11111111-1111-1111-1111-111111111111'
\set tenant_b '22222222-2222-2222-2222-222222222222'

-- Setup (as owner, like a migration) ----------------------------------------
SET ROLE sacco_owner;
DROP TABLE IF EXISTS sacco.rls_probe;
DROP TABLE IF EXISTS sacco.rls_probe_journal;
CREATE TABLE sacco.rls_probe (
    id        bigserial PRIMARY KEY,
    tenant_id uuid NOT NULL,
    note      text NOT NULL
);
SELECT sacco.enable_tenant_rls('sacco.rls_probe');

CREATE TABLE sacco.rls_probe_journal (
    id        bigserial PRIMARY KEY,
    tenant_id uuid NOT NULL,
    amount    numeric(18,2) NOT NULL
);
SELECT sacco.enable_tenant_rls('sacco.rls_probe_journal');
SELECT sacco.make_append_only('sacco.rls_probe_journal');
RESET ROLE;

-- Seed as the application, one tenant at a time ------------------------------
SET ROLE sacco_app;
BEGIN;
SELECT set_config('app.tenant_id', :'tenant_a', true);
INSERT INTO sacco.rls_probe (tenant_id, note) VALUES (:'tenant_a', 'a1'), (:'tenant_a', 'a2');
INSERT INTO sacco.rls_probe_journal (tenant_id, amount) VALUES (:'tenant_a', 100.00);
COMMIT;
BEGIN;
SELECT set_config('app.tenant_id', :'tenant_b', true);
INSERT INTO sacco.rls_probe (tenant_id, note) VALUES (:'tenant_b', 'b1');
COMMIT;

-- Checks ------------------------------------------------------------------------
DO $$
DECLARE
    n int;
BEGIN
    -- 1. No tenant set -> no rows (fail closed)
    PERFORM set_config('app.tenant_id', '', false);
    SELECT count(*) INTO n FROM sacco.rls_probe;
    IF n <> 0 THEN RAISE EXCEPTION 'CHECK 1 FAILED: % rows visible without tenant', n; END IF;

    -- 2. Tenant A sees only its 2 rows
    PERFORM set_config('app.tenant_id', '11111111-1111-1111-1111-111111111111', false);
    SELECT count(*) INTO n FROM sacco.rls_probe;
    IF n <> 2 THEN RAISE EXCEPTION 'CHECK 2 FAILED: tenant A sees % rows, expected 2', n; END IF;

    -- 3. Tenant A cannot update or delete tenant B rows (0 rows affected)
    UPDATE sacco.rls_probe SET note = 'hacked' WHERE note = 'b1';
    GET DIAGNOSTICS n = ROW_COUNT;
    IF n <> 0 THEN RAISE EXCEPTION 'CHECK 3 FAILED: tenant A updated % tenant B rows', n; END IF;
    DELETE FROM sacco.rls_probe WHERE note = 'b1';
    GET DIAGNOSTICS n = ROW_COUNT;
    IF n <> 0 THEN RAISE EXCEPTION 'CHECK 3 FAILED: tenant A deleted % tenant B rows', n; END IF;

    -- 4. Tenant A cannot insert a row for tenant B
    BEGIN
        INSERT INTO sacco.rls_probe (tenant_id, note) VALUES ('22222222-2222-2222-2222-222222222222', 'smuggled');
        RAISE EXCEPTION 'CHECK 4 FAILED: cross-tenant insert was allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        NULL; -- expected: new row violates row-level security policy
    END;

    -- 5. Tenant A cannot move its own row to tenant B
    BEGIN
        UPDATE sacco.rls_probe SET tenant_id = '22222222-2222-2222-2222-222222222222' WHERE note = 'a1';
        RAISE EXCEPTION 'CHECK 5 FAILED: row moved to another tenant';
    EXCEPTION WHEN insufficient_privilege THEN
        NULL; -- expected
    END;

    -- 6. Tenant B sees only its row, still unchanged
    PERFORM set_config('app.tenant_id', '22222222-2222-2222-2222-222222222222', false);
    SELECT count(*) INTO n FROM sacco.rls_probe WHERE note = 'b1';
    IF n <> 1 THEN RAISE EXCEPTION 'CHECK 6 FAILED: tenant B row missing or changed'; END IF;
    SELECT count(*) INTO n FROM sacco.rls_probe;
    IF n <> 1 THEN RAISE EXCEPTION 'CHECK 6 FAILED: tenant B sees % rows, expected 1', n; END IF;

    -- 7. Append-only: UPDATE and DELETE on the journal are rejected
    PERFORM set_config('app.tenant_id', '11111111-1111-1111-1111-111111111111', false);
    BEGIN
        UPDATE sacco.rls_probe_journal SET amount = 0;
        RAISE EXCEPTION 'CHECK 7 FAILED: journal UPDATE was allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        NULL; -- expected
    END;
    BEGIN
        DELETE FROM sacco.rls_probe_journal;
        RAISE EXCEPTION 'CHECK 7 FAILED: journal DELETE was allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        NULL; -- expected
    END;
    SELECT count(*) INTO n FROM sacco.rls_probe_journal;
    IF n <> 1 THEN RAISE EXCEPTION 'CHECK 7 FAILED: journal rows changed'; END IF;

    -- 8. The application cannot call the DDL helpers
    BEGIN
        PERFORM sacco.enable_tenant_rls('sacco.rls_probe');
        RAISE EXCEPTION 'CHECK 8 FAILED: app role could call enable_tenant_rls';
    EXCEPTION WHEN insufficient_privilege THEN
        NULL; -- expected
    END;
END;
$$;
RESET ROLE;

-- 10. Tenant set per transaction does not survive the transaction (pool-reuse safety)
SET ROLE sacco_app;
SELECT set_config('app.tenant_id', '', false);  -- clear the session-level value used by the checks above
BEGIN;
SELECT set_config('app.tenant_id', :'tenant_a', true);
COMMIT;
DO $$
DECLARE n int;
BEGIN
    IF sacco.current_tenant_id() IS NOT NULL THEN
        RAISE EXCEPTION 'CHECK 10 FAILED: tenant setting survived its transaction';
    END IF;
    SELECT count(*) INTO n FROM sacco.rls_probe;
    IF n <> 0 THEN RAISE EXCEPTION 'CHECK 10 FAILED: % rows visible after the transaction ended', n; END IF;
END;
$$;
RESET ROLE;

-- 11. Policies use the once-per-query form
DO $$
DECLARE q text;
BEGIN
    SELECT pg_get_expr(polqual, polrelid) INTO q FROM pg_policy
    WHERE polname = 'tenant_isolation' AND polrelid = 'sacco.rls_probe'::regclass;
    IF q NOT LIKE '%SELECT sacco.current_tenant_id()%' THEN
        RAISE EXCEPTION 'CHECK 11 FAILED: policy is not wrapped in (SELECT ...): %', q;
    END IF;
END;
$$;

-- 12. The worker role (sacco_system) sees every tenant but still cannot change journals
SET ROLE sacco_system;
DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM sacco.rls_probe;
    IF n <> 3 THEN RAISE EXCEPTION 'CHECK 12 FAILED: worker role sees % rows, expected 3', n; END IF;
    BEGIN
        UPDATE sacco.rls_probe_journal SET amount = 0;
        RAISE EXCEPTION 'CHECK 12 FAILED: worker role could update the journal';
    EXCEPTION WHEN insufficient_privilege THEN
        NULL; -- expected
    END;
END;
$$;
RESET ROLE;

-- 9. The owner (migrations) is also subject to RLS because of FORCE
SET ROLE sacco_owner;
DO $$
DECLARE n int;
BEGIN
    PERFORM set_config('app.tenant_id', '', false);
    SELECT count(*) INTO n FROM sacco.rls_probe;
    IF n <> 0 THEN RAISE EXCEPTION 'CHECK 9 FAILED: owner sees % rows without tenant', n; END IF;
END;
$$;

-- Cleanup
DROP TABLE sacco.rls_probe;
DROP TABLE sacco.rls_probe_journal;
RESET ROLE;

\echo 'ALL RLS CHECKS PASSED'
