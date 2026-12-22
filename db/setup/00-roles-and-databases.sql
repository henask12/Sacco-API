-- 00-roles-and-databases.sql
-- Run once per PostgreSQL server as a superuser (e.g. postgres), with psql:
--   psql -U postgres -v owner_password='...' -v app_password='...' -v system_password='...' -f db/setup/00-roles-and-databases.sql
-- Creates:
--   sacco_owner : owns schemas and tables; used ONLY for migrations
--   sacco_app   : used by the running application; subject to row-level security
--   sacco_system: used ONLY by the worker host for cross-tenant infrastructure (outbox relay,
--                 tenant dispatcher); bypasses row-level security, so no other code may use it
--   databases   : sacco_dev, sacco_test (owned by sacco_owner)
-- Safe to re-run: existing roles/databases are left alone (passwords are updated).

\set ON_ERROR_STOP on

-- Roles -----------------------------------------------------------------------
SELECT format('CREATE ROLE sacco_owner LOGIN PASSWORD %L NOSUPERUSER NOCREATEROLE NOCREATEDB NOBYPASSRLS', :'owner_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'sacco_owner') \gexec

SELECT format('ALTER ROLE sacco_owner PASSWORD %L', :'owner_password') \gexec

SELECT format('CREATE ROLE sacco_app LOGIN PASSWORD %L NOSUPERUSER NOCREATEROLE NOCREATEDB NOBYPASSRLS', :'app_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'sacco_app') \gexec

SELECT format('ALTER ROLE sacco_app PASSWORD %L', :'app_password') \gexec

SELECT format('CREATE ROLE sacco_system LOGIN PASSWORD %L NOSUPERUSER NOCREATEROLE NOCREATEDB BYPASSRLS', :'system_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'sacco_system') \gexec

SELECT format('ALTER ROLE sacco_system PASSWORD %L', :'system_password') \gexec

-- The application role must never bypass RLS, even by accident.
ALTER ROLE sacco_app NOBYPASSRLS;
ALTER ROLE sacco_owner NOBYPASSRLS;
ALTER ROLE sacco_system BYPASSRLS;

-- Databases -------------------------------------------------------------------
SELECT 'CREATE DATABASE sacco_dev OWNER sacco_owner ENCODING ''UTF8'' TEMPLATE template0'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'sacco_dev') \gexec

SELECT 'CREATE DATABASE sacco_test OWNER sacco_owner ENCODING ''UTF8'' TEMPLATE template0'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'sacco_test') \gexec

-- Only our roles may connect.
REVOKE CONNECT ON DATABASE sacco_dev FROM PUBLIC;
REVOKE CONNECT ON DATABASE sacco_test FROM PUBLIC;
GRANT CONNECT ON DATABASE sacco_dev TO sacco_owner, sacco_app, sacco_system;
GRANT CONNECT ON DATABASE sacco_test TO sacco_owner, sacco_app, sacco_system;
