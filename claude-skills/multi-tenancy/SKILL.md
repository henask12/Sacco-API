---
name: multi-tenancy
description: How tenant isolation works in this project (shared PostgreSQL database, tenant_id column, EF Core query filters, row-level security) and the checklist for adding entities, queries, endpoints, jobs and migrations without leaking data between SACCOs. Use whenever you add or change any table, query, endpoint or background job.
---

# Multi-tenancy

Model: one database, one schema, `tenant_id uuid not null` on every tenant-owned table. Two layers of protection: EF Core global query filters and PostgreSQL RLS. See `docs/04-architecture.md §4` and ADR-001.

## Adding a tenant-owned entity — checklist

1. Implement `ITenantOwned` (`Guid TenantId { get; }`). Do not set `TenantId` manually in use cases; the `TenantStampInterceptor` sets it on insert and throws on mismatch.
2. EF configuration:
   - The global filter is applied automatically to all `ITenantOwned` types in `OnModelCreating`; confirm the new type is picked up.
   - Unique indexes include tenant: `HasIndex(x => new { x.TenantId, x.Code }).IsUnique()`.
   - Foreign keys to other tenant-owned entities are composite: `(TenantId, OtherId)` → principal key `(TenantId, Id)` (declare `HasAlternateKey(x => new { x.TenantId, x.Id })` on the principal).
   - Indexes used in lists start with `TenantId`.
3. Migration: enable RLS on the new table with the helper, which emits:

```sql
ALTER TABLE <table> ENABLE ROW LEVEL SECURITY;
ALTER TABLE <table> FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON <table>
  USING (tenant_id = (SELECT sacco.current_tenant_id()))
  WITH CHECK (tenant_id = (SELECT sacco.current_tenant_id()));
-- In practice: SELECT sacco.enable_tenant_rls('sacco.<table>');  (db/setup/01-database-security.sql)
GRANT SELECT, INSERT, UPDATE, DELETE ON <table> TO sacco_app;  -- append-only tables: SELECT, INSERT only
```

4. Add the entity to the isolation test fixture data (rows for tenant A and tenant B).

## Queries

- Never call `IgnoreQueryFilters()` in tenant code. Platform code that must cross tenants lives under the `Platform` area, uses the platform DbContext/connection, and is reviewed.
- Raw SQL and Dapper queries bypass EF filters: always include `WHERE tenant_id = @tenantId` **and** rely on RLS (the connection has `app.tenant_id` set). Never build SQL with string concatenation.
- Never accept `tenantId` from request body, query string or route. Use `ITenantContext.TenantId` from the token.
- IDs from the client are looked up through the filtered DbContext; a foreign tenant's ID must produce 404, not 403 (do not reveal existence).
- Member API: within a tenant, members are a second isolation boundary — take the member from `ICurrentMember` and add member isolation tests (see the `api-design` skill).

## Connection and RLS context

- **Per transaction, never per connection (ADR-022):** `TenantTransactionInterceptor` (a `DbTransactionInterceptor`, sync and async) runs `select set_config('app.tenant_id', @id, true)` right after every `BEGIN`. The value vanishes at commit/rollback, so a pooled connection can never carry one tenant's setting to the next request. Do not remove or bypass it.
- Every unit of work — reads included — runs in an explicit transaction. **`TransactionScope` is banned** (Npgsql can skip its connection reset there). Dapper goes through `ITenantConnectionFactory`, which opens a transaction and sets the tenant the same way. Never use `UsePhysicalConnectionInitializer` for the tenant.
- Cross-tenant infrastructure (outbox relay, tenant dispatcher) runs only in `Sacco.Worker` as the `sacco_system` role (BYPASSRLS). No other code uses that role.
- Views: `CREATE VIEW … WITH (security_invoker = true)` so RLS applies to the caller.
- The app uses role `sacco_app` (not table owner) so RLS is enforced. Migrations use `sacco_owner`.
- If `app.tenant_id` is not set, RLS returns no rows — this is intentional fail-closed behaviour.

## Endpoints

- Tenant endpoints require an authenticated user with a `tenant_id` claim; the tenant must be Active.
- Platform endpoints (`/api/v1/platform/...`) use platform policies and never return member-level data unless a support access grant exists (and is audited).
- Add the endpoint to the isolation test suite: tenant A user calling with tenant B resource IDs gets 404, list endpoints return only A's rows, writes cannot target B.

## Background jobs

- Jobs take `tenantId` as a parameter; the job wrapper sets `ITenantContext`, and every transaction the job opens sets `app.tenant_id` through the same interceptor.
- Dispatcher jobs that loop over tenants only read the `tenants` table and enqueue per-tenant jobs; they never touch tenant data.
- Job idempotency rows (`job_runs`) are per tenant.

## Caching, files, logs

- Cache keys include tenant: `t:{tenantId}:product:{id}:v{version}`.
- File storage paths include tenant: `/{tenantId}/members/{memberId}/...`; check tenant on download.
- Logs include `TenantId` as a structured property; never log member PII in plain text.

## Review checklist

- [ ] New table has `tenant_id`, RLS enabled and forced, correct grants
- [ ] Unique indexes and FKs include `tenant_id`
- [ ] No `IgnoreQueryFilters()`, no tenant from input
- [ ] Raw SQL filtered by tenant
- [ ] Isolation tests added and green (incl. pool-reuse test: tenant A then tenant B on the same pooled connection)
- [ ] No `TransactionScope`, no per-connection tenant setting
- [ ] Cache keys and file paths tenant-scoped
