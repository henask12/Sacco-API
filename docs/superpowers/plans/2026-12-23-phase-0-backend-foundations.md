# Phase 0 — Backend Foundations Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A .NET 10 solution that builds with no warnings and proves the foundations everything else builds on: layered projects, money and calendar kernel, tenant isolation in EF Core **and** PostgreSQL row-level security, and an API host with ProblemDetails, correlation IDs, health checks, three OpenAPI documents, compression, rate limiting, ETags and idempotency.

**Architecture:** Clean layers as in docs/04 §3 (`Api → Application → Domain`, `Infrastructure → Application, Domain`), one PostgreSQL database shared by tenants with `tenant_id` on every tenant table. The tenant comes only from the authenticated principal; EF applies a named `Tenant` query filter, a save interceptor stamps `TenantId`, and a transaction interceptor sets `app.tenant_id` with `set_config(..., true)` after every `BEGIN`, so RLS backs up EF and covers raw SQL. Endpoints are grouped by surface (staff, member, platform), each with its own OpenAPI document. No business endpoints in this phase: the API endpoints in the tests exist only in the test project.

**Tech Stack:** .NET 10 LTS (SDK 10.0.405, `global.json` 10.0.100 latestFeature) · ASP.NET Core 10 minimal APIs · EF Core 10.0.16 + Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4 + EFCore.NamingConventions 10.0.1 · Microsoft.AspNetCore.OpenApi 10.0.16 · Serilog.AspNetCore 11.0.1 · xUnit v3 4.0.4 on Microsoft.Testing.Platform v2 · Shouldly 4.3.0 · TngTech.ArchUnitNET.xUnitV3 0.13.5 · Microsoft.CodeAnalysis.BannedApiAnalyzers 5.6.0 · PostgreSQL 18 (CI; local runs may use 16 — see Global Constraints).

**Spec:** `docs/06-implementation-plan.md` Phase 0 (deliverables and exit criteria). Supporting: `docs/04-architecture.md` §3, §3.1, §4, §8; `docs/03-business-rules.md` §1; `docs/05-data-model.md` §1; `docs/13-api-design.md` §2, §5, §7, §8, §11; `docs/research/SACCO backend design research.md` (recommendations 3, 6, 7, 14, 15); `db/setup/*.sql`; `CLAUDE.md` rules.

## Global Constraints

- Target `net10.0` only; `TreatWarningsAsErrors`, `Nullable`, `AnalysisLevel latest-recommended` already in `Directory.Build.props`. Central package management in `Directory.Packages.props` with the exact versions in Tech Stack.
- No Docker, no Testcontainers. Tests use the natively installed PostgreSQL through connection strings from environment variables.
- Money and rates are `decimal`; never `float`/`double`. Rounding only through `MoneyRounding` with an explicit `MidpointRounding` (`HalfUp` = `AwayFromZero`, `HalfEven` = `ToEven`). Parameterless `Math.Round`/`decimal.Round`, `TransactionScope`, `DateTime.Now`, `DateTime.Today`, `DateTimeOffset.Now` are banned by `BannedSymbols.txt` (use `TimeProvider`).
- Tenant identity only from the authenticated principal's `tenant_id` claim — never from route, query, body or headers.
- The tenant is set per transaction, never per connection: `SELECT set_config('app.tenant_id', @tenant, true)` straight after every `BEGIN` (sync and async). Every unit of work, reads included, runs in an explicit transaction.
- Tables live in schema `sacco` (the setup scripts grant `sacco_app` there and revoke `CREATE` on `public`). snake_case names. Primary keys `uuid` from `Guid.CreateVersion7()` in .NET. Unique business keys include `tenant_id`.
- Roles: migrations as `sacco_owner`; the API as `sacco_app` (RLS applies); `sacco_system` (BYPASSRLS) only for the worker later.
- Errors are RFC 9457 ProblemDetails with `code`, `title`, `status`, `traceId`, and `errors` for field errors. Status codes per docs/13 §7.
- JSON: money and rates as strings; `NumberHandling` strict; dates ISO `yyyy-MM-dd`.
- Surfaces: staff `/api/v1/...` (group `staff`), member `/api/v1/me/...` (`member`), platform `/api/v1/platform/...` (`platform`); an OpenAPI document per surface containing exactly its group.
- PostgreSQL 18 is pinned for CI and production. This workspace has only PostgreSQL 16: nothing in this phase may need 18-only features (UUIDv7 comes from .NET, not `uuidv7()`).
- Branch `feature/phase-0-backend-foundations` from `main`; merged with `--no-ff` after the final review. Never commit secrets: passwords come from environment variables.

## Review Focus

- **A pooled connection carries tenant A's setting into tenant B's request** → every query from B must see only B; a query outside a transaction must see nothing. Test: Task 5 `pool_reuse_never_leaks_the_previous_tenant`.
- **A request without a tenant claim reaches a tenant endpoint** → 401 without a principal, 403 `TENANT_REQUIRED` with a principal but no tenant claim; never a 500 or an unfiltered query. Test: Task 6.
- **The same Idempotency-Key is replayed with a different body, or by another tenant** → 422 `IDEMPOTENCY_KEY_REUSED` for a different body; another tenant's identical key is independent. Test: Task 8.
- **Money arrives split across JSON buffer segments** → the decimal string converter reads it exactly. Test: Task 7 `reads_a_decimal_string_split_across_segments`.
- **An endpoint without a group name** → appears in no OpenAPI document (not in all three). Test: Task 7.

---

## File Structure

| Path | Responsibility |
|---|---|
| `Sacco.slnx`, `Directory.Packages.props`, `BannedSymbols.txt`, `global.json` (test runner), `.config/dotnet-tools.json` (`dotnet-ef` 10.0.16) | Solution, packages, banned APIs, tools |
| `src/Sacco.Domain/` | `Common/Money/` (`RoundingMode`, `MoneyRounding`, `DecimalMath`, `Allocation`), `Common/Calendar/` (`EthiopianDate`, `EthiopianCalendar`, `IsoDate`), `Common/ITenantOwned.cs`, `Tenancy/Tenant.cs`, `Organisation/Branch.cs` |
| `src/Sacco.Application/` | `Common/ITenantContext.cs`, `Common/IUnitOfWork.cs`, `Common/Errors/` (`AppException`, `BusinessRuleException`, `NotFoundException`, `RequestValidationException`) |
| `src/Sacco.Infrastructure/` | `Persistence/SaccoDbContext.cs`, `Persistence/Configurations/*`, `Persistence/Interceptors/` (`TenantStampingInterceptor`, `TenantTransactionInterceptor`), `Persistence/Migrations/`, `Persistence/TenantConnectionFactory.cs`, `Persistence/UnitOfWork.cs`, `Idempotency/` (store + entity), `DependencyInjection.cs` |
| `src/Sacco.Api/` | `Program.cs`, `Hosting/` (Serilog, problem details, correlation, tenant resolution, rate limiting, compression, OpenAPI, health), `Endpoints/IEndpointModule.cs`, `Endpoints/Surfaces.cs`, `Http/ETags.cs`, `Http/IdempotencyFilter.cs`, `Json/DecimalStringConverter.cs` |
| `src/Sacco.Worker/`, `src/Sacco.Iam/`, `src/Sacco.Iam.Validation/` | Empty shells that build (filled in Phase 1A and the jobs phase) |
| `tests/Sacco.Domain.Tests/` | Money, calendar (shared fixture), ISO dates |
| `tests/Sacco.Architecture.Tests/` | Layer rules (ArchUnitNET) |
| `tests/Sacco.Database.Tests/` | PostgreSQL: migration, EF filter, stamping, RLS, pool reuse, catalogue, connection factory — parallelization off |
| `tests/Sacco.Api.Tests/` | `WebApplicationFactory` host tests with test-only endpoints (`TestEndpoints : IEndpointModule`) and a test authentication scheme |
| `ci/github-ci.yml`, `docs/16-developer-setup.md`, `docs/06-implementation-plan.md` | CI backend job, backend setup, progress |

Test database connection strings (environment, never committed): `SACCO_TEST_OWNER` (sacco_owner on `sacco_test`) and `SACCO_TEST_APP` (sacco_app on `sacco_test`). Defaults are absent: tests that need the database fail with a message naming the variables.

---

### Task 1: Solution skeleton, packages, banned APIs, layer rules

**Files:** Create `Sacco.slnx`; the 7 `src/` projects and 4 `tests/` projects above; `Directory.Packages.props`; `BannedSymbols.txt`; `.config/dotnet-tools.json`; `tests/Sacco.Architecture.Tests/LayerRules.cs`. Modify `global.json` (add `"test": { "runner": "Microsoft.Testing.Platform" }`), `Directory.Build.props` (`ManagePackageVersionsCentrally`; `BannedApiAnalyzers` + `AdditionalFiles BannedSymbols.txt` for every `src/` project; `IsTestProject` projects get `xunit.v3.mtp-v2` and `Shouldly` implicitly and `<NoWarn>CA1707</NoWarn>` for snake_case test names).

**Interfaces:**
- Produces: project references — `Domain` (none); `Application` → Domain; `Infrastructure` → Application, Domain; `Iam.Validation` → Application; `Iam` → Application, Domain; `Api` → Application, Infrastructure, Iam.Validation; `Worker` → Application, Infrastructure. Test projects reference what they test.
- `BannedSymbols.txt` entries (exact): `M:System.Math.Round(System.Decimal)`, `M:System.Math.Round(System.Decimal,System.Int32)`, `M:System.Math.Round(System.Double)`, `M:System.Math.Round(System.Double,System.Int32)`, `M:System.Decimal.Round(System.Decimal)`, `M:System.Decimal.Round(System.Decimal,System.Int32)`, `T:System.Transactions.TransactionScope`, `P:System.DateTime.Now`, `P:System.DateTime.Today`, `P:System.DateTimeOffset.Now` — each with a reason after `;`.

- [ ] **Step 1: Write the failing architecture tests** in `LayerRules.cs` (ArchUnitNET, assemblies loaded from marker types `Sacco.Domain.AssemblyMarker` etc.):
  - `domain_depends_on_nothing_but_the_base_library` — Domain types do not depend on any type in namespaces `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Npgsql`, `Sacco.Application`, `Sacco.Infrastructure`, `Sacco.Api`.
  - `application_does_not_depend_on_infrastructure_or_frameworks` — not on `Sacco.Infrastructure`, `Sacco.Api`, `Microsoft.EntityFrameworkCore`, `Npgsql`, `Microsoft.AspNetCore`.
  - `iam_validation_does_not_depend_on_infrastructure` — not on `Sacco.Infrastructure`, `Microsoft.EntityFrameworkCore`.
- [ ] **Step 2:** `dotnet test tests/Sacco.Architecture.Tests` → FAIL (marker types missing).
- [ ] **Step 3:** Create the projects, references, `AssemblyMarker` classes, packages, banned symbols, tool manifest.
- [ ] **Step 4:** `dotnet build Sacco.slnx -warnaserror` → 0 warnings; `dotnet test --solution Sacco.slnx` → architecture tests PASS.
- [ ] **Step 5 (banned API proof):** add `_ = Math.Round(1.005m);` to a Domain file, build → error `RS0030`; remove it.
- [ ] **Step 6: Commit** `Phase 0 Task 1: solution skeleton, central packages, banned APIs, layer rules`.

### Task 2: Money kernel — rounding, powers, allocation

**Files:** Create `src/Sacco.Domain/Common/Money/{RoundingMode.cs,MoneyRounding.cs,DecimalMath.cs,Allocation.cs}`; test `tests/Sacco.Domain.Tests/Money/*Tests.cs`.

**Interfaces:**
- `public enum RoundingMode { HalfUp, HalfEven }`
- `public static class MoneyRounding { decimal Round(decimal value, RoundingMode mode, int decimals = 2); bool HasAtMostDecimals(decimal value, int decimals); void EnsureScale(decimal value, int decimals = 2); }` — `EnsureScale` throws `ArgumentException` when the value has more decimals (trailing zeros don't count: `1.2500m` has 2).
- `public static class DecimalMath { decimal Power(decimal value, int exponent); }` — exponent ≥ 0, repeated multiplication; `ArgumentOutOfRangeException` for negative.
- `public static class Allocation { IReadOnlyList<decimal> LargestRemainder(decimal total, IReadOnlyList<decimal> weights); }` — same rules as Sacco-UI `packages/lib` `allocate`: floor to cents, then one cent each to the largest remainders, ties to the earlier index; total must be ≥ 0 with at most 2 decimals; weights non-empty, non-negative, not all zero (`ArgumentException`).

- [ ] **Step 1: Failing tests** (Shouldly):
  - `half_up_rounds_ties_away_from_zero`: `Round(0.125m, HalfUp)` = `0.13m`; `Round(-0.125m, HalfUp)` = `-0.13m`; `Round(2.5m, HalfUp, 0)` = `3m`.
  - `half_even_rounds_ties_to_even`: `Round(0.125m, HalfEven)` = `0.12m`; `Round(0.135m, HalfEven)` = `0.14m`; `Round(2.5m, HalfEven, 0)` = `2m`.
  - `ensure_scale_rejects_more_than_two_decimals`: `EnsureScale(1.255m)` throws; `EnsureScale(1.2500m)` does not.
  - `power_multiplies_exactly`: `Power(1.01m, 12)` = `1.126825030131969720661201m`; `Power(5m, 0)` = `1m`; negative exponent throws.
  - `largest_remainder_matches_the_typescript_cases`: `(100.00, [1,1,1])` → `[33.34, 33.33, 33.33]`; `(90000.00, [45000,45000])` → `[45000.00, 45000.00]`; `(10.00, [30000,45000,45000])` → `[2.50, 3.75, 3.75]`; `(0.05, [1,1])` → `[0.03, 0.02]`; sum always equals total (also for `(1000.00, [3,3,3,1])`).
  - `largest_remainder_rejects_bad_input`: negative total, empty weights, negative weight, all-zero weights throw.
- [ ] **Step 2:** `dotnet test tests/Sacco.Domain.Tests` → FAIL (types missing).
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** → PASS. **Step 5: Commit** `Phase 0 Task 2: MoneyRounding, DecimalMath.Power, largest-remainder allocation`.

### Task 3: Ethiopian calendar and ISO dates (shared fixture)

**Files:** Create `src/Sacco.Domain/Common/Calendar/{EthiopianDate.cs,EthiopianCalendar.cs,IsoDate.cs}`; test `tests/Sacco.Domain.Tests/Calendar/*Tests.cs`; the test project copies `tests/fixtures/ethiopian-calendar.json` to its output (`<None Include="..\fixtures\ethiopian-calendar.json" CopyToOutputDirectory="PreserveNewest" />`).

**Interfaces:**
- `public readonly record struct EthiopianDate(int Year, int Month, int Day)` — Month 1–13; constructor validation lives in `EthiopianCalendar.IsValid`.
- `public static class EthiopianCalendar { EthiopianDate ToEthiopian(DateOnly date); DateOnly ToGregorian(EthiopianDate date); bool IsLeapYear(int year); int DaysInMonth(int year, int month); bool IsValid(EthiopianDate date); }` — leap year when `year % 4 == 3` (fixture rule); Pagume has 6 days in a leap year, else 5; `ToGregorian` throws `ArgumentOutOfRangeException` for an invalid date. Algorithm: Julian day number arithmetic (no floating point).
- `public static class IsoDate { DateOnly Parse(string value); bool TryParse(string? value, out DateOnly date); string Format(DateOnly date); }` — exactly `yyyy-MM-dd`, invariant culture, no other formats.

- [ ] **Step 1: Failing tests:**
  - `matches_every_case_in_the_shared_fixture` — for each of the 672 cases: `ToEthiopian(gregorian)` equals the case, and `ToGregorian(case)` equals the Gregorian date.
  - `pagume_has_six_days_only_in_leap_years`: `DaysInMonth(2015, 13)` = 6, `DaysInMonth(2016, 13)` = 5; `ToGregorian(new(2015, 13, 6))` = `2023-09-11`; `ToGregorian(new(2016, 13, 6))` throws.
  - `iso_date_accepts_only_yyyy_mm_dd`: `Parse("2026-12-23")` ok; `TryParse` false for `"2026-1-2"`, `"23/12/2026"`, `"2026-12-23T00:00"`, `null`; `Format(new DateOnly(2027, 1, 7))` = `"2027-01-07"`.
- [ ] **Step 2:** → FAIL. **Step 3:** Implement. **Step 4:** → PASS (672 + 2 tests).
- [ ] **Step 5: Commit** `Phase 0 Task 3: Ethiopian calendar against the shared fixture, ISO dates`.

### Task 4: Tenant-aware EF Core model, interceptors and first migration

**Files:** Create Domain `Common/ITenantOwned.cs`, `Tenancy/Tenant.cs`, `Organisation/Branch.cs`; Application `Common/ITenantContext.cs`, `Common/IUnitOfWork.cs`; Infrastructure `Persistence/SaccoDbContext.cs`, `Persistence/Configurations/{TenantConfiguration,BranchConfiguration}.cs`, `Persistence/Interceptors/{TenantStampingInterceptor,TenantTransactionInterceptor}.cs`, `Persistence/UnitOfWork.cs`, `Persistence/TenantMismatchException.cs`, `Persistence/Migrations/<ts>_Initial.cs`, `Persistence/DesignTimeDbContextFactory.cs` (reads `SACCO_OWNER_CONNECTION`), `DependencyInjection.cs`; tests `tests/Sacco.Database.Tests/{DatabaseFixture.cs,TenantIsolationTests.cs,xunit.runner.json}`.

**Interfaces:**
- `public interface ITenantOwned { Guid TenantId { get; } }` (Domain). Entities expose `TenantId` with a private setter; the interceptor sets it through EF (`entry.Property(nameof(ITenantOwned.TenantId)).CurrentValue`).
- `Tenant` (platform, not tenant-owned): `Id`, `Code` (unique), `LegalName`, `DisplayNameEn`, `DisplayNameAm`, `Status` (`TenantStatus { Active, Suspended, Closed }` stored as upper-case text), `CreatedAt` (`DateTimeOffset`). Table `sacco.tenants`.
- `Branch : ITenantOwned`: `Id`, `TenantId`, `Code`, `NameEn`, `NameAm`, `Status` (`RecordStatus { PendingApproval, Active, Inactive }` stored as `PENDING_APPROVAL|ACTIVE|INACTIVE`), `Version` (`long`, concurrency token, +1 on every update). Table `sacco.branches`, `UNIQUE (tenant_id, code)`, FK `tenant_id → tenants(id)`, index starting with `tenant_id`. Factory `Branch.Create(string code, string nameEn, string nameAm)` with `Guid.CreateVersion7()`.
- `public interface ITenantContext { Guid? TenantId { get; } }` (Application); `TenantContext` (Infrastructure, scoped, settable once via `Set(Guid)`; second different `Set` throws).
- `SaccoDbContext(DbContextOptions<SaccoDbContext>, ITenantContext)`: default schema `sacco`, snake_case naming, named filter `"Tenant"` on every `ITenantOwned` entity type: `e => e.TenantId == _tenant.TenantId` (a null tenant matches nothing).
- `TenantStampingInterceptor : SaveChangesInterceptor` — Added `ITenantOwned` with `Guid.Empty` gets the context tenant; Added/Modified with a different tenant, or any `TenantId` modification, throws `TenantMismatchException`; no tenant in context + tenant-owned change throws `TenantMismatchException("No tenant in context")`.
- `TenantTransactionInterceptor : DbTransactionInterceptor` — overrides **both** `TransactionStarted` and `TransactionStartedAsync`; runs `SELECT set_config('app.tenant_id', @tenant, true)` on the transaction's connection with the context tenant (or `''` when none).
- `public interface IUnitOfWork { Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken); }` — begins a transaction, commits on success, rolls back on exception.
- `services.AddSaccoPersistence(string appConnectionString)` in `DependencyInjection.cs` registers the context with both interceptors, `TenantContext` as scoped `ITenantContext`, `IUnitOfWork`.
- Migration `Initial`: creates `tenants` and `branches`, then `migrationBuilder.Sql("SELECT sacco.enable_tenant_rls('sacco.branches');")`.
- `DatabaseFixture` (collection fixture): reads `SACCO_TEST_OWNER`/`SACCO_TEST_APP`; drops every table in schema `sacco` owned by `sacco_owner` (including `__EFMigrationsHistory`), runs `MigrateAsync()` as owner, then seeds two tenants (`Tenant A`, `Tenant B`) and one branch each **as owner with `app.tenant_id` set per tenant**. `CreateContext(Guid? tenant)` returns a `sacco_app` context. `xunit.runner.json`: `"parallelizeTestCollections": false`.

- [ ] **Step 1: Failing tests** (`TenantIsolationTests`):
  - `ef_filter_returns_only_the_current_tenants_branches` — tenant A context in a unit of work: `Branches.ToListAsync()` → only A's code.
  - `rls_blocks_another_tenants_rows_even_without_the_ef_filter` — A context, transaction, `Branches.IgnoreQueryFilters()` → only A's.
  - `nothing_is_visible_without_a_transaction` — A context, no transaction, `IgnoreQueryFilters()` → empty.
  - `nothing_is_visible_without_a_tenant` — null tenant, in a transaction → empty.
  - `insert_is_stamped_with_the_current_tenant` — A adds `Branch.Create("GERJI", …)` → saved row has A's id.
  - `insert_for_another_tenant_is_rejected` — A context, entity whose `TenantId` is B (set via EF entry) → `TenantMismatchException`; raw SQL `INSERT … tenant_id = B` inside A's transaction → PostgreSQL error `42501` (RLS WITH CHECK).
  - `the_tenant_setting_ends_with_the_transaction` — after commit, on the same connection, `current_setting('app.tenant_id', true)` is `''` or null.
- [ ] **Step 2:** Create `sacco_test` roles/databases (`scripts/setup-db.sh` with password env vars), export `SACCO_TEST_OWNER`/`SACCO_TEST_APP`; `dotnet test tests/Sacco.Database.Tests` → FAIL (types missing).
- [ ] **Step 3:** Implement; generate the migration with `dotnet ef migrations add Initial -p src/Sacco.Infrastructure -s src/Sacco.Infrastructure -o Persistence/Migrations` and add the RLS SQL.
- [ ] **Step 4:** → PASS. **Step 5: Commit** `Phase 0 Task 4: tenant filter, stamping and transaction interceptors, first migration with RLS`.

### Task 5: Raw SQL connections, pool reuse and the RLS catalogue

**Files:** Create Application `Common/ITenantConnectionFactory.cs`; Infrastructure `Persistence/TenantConnectionFactory.cs`, `Persistence/TenantConnection.cs`; tests `tests/Sacco.Database.Tests/{RawSqlTenancyTests.cs,RlsCatalogueTests.cs}`.

**Interfaces:**
- `public interface ITenantConnectionFactory { Task<ITenantConnection> OpenAsync(CancellationToken cancellationToken); }`; `public interface ITenantConnection : IAsyncDisposable { DbConnection Connection { get; } DbTransaction Transaction { get; } Task CommitAsync(CancellationToken cancellationToken); }` — opening begins a transaction and sets the tenant exactly as Task 4's interceptor; disposing without commit rolls back. Throws `TenantMismatchException("No tenant in context")` when the context has none. Uses the registered `NpgsqlDataSource` (sacco_app).

- [ ] **Step 1: Failing tests:**
  - `connection_factory_sees_only_the_current_tenant` — A: `SELECT code FROM sacco.branches` → A's only.
  - `pool_reuse_never_leaks_the_previous_tenant` — data source with `Maximum Pool Size=1`: A's transaction (sees A) commits; B's transaction on the same physical connection (assert same `pg_backend_pid()`) sees only B; then a plain query outside any transaction sees nothing.
  - `every_tenant_table_has_forced_rls_and_the_isolation_policy` — for every table in schema `sacco` with a `tenant_id` column: `relrowsecurity` and `relforcerowsecurity` are true and a policy named `tenant_isolation` exists; the list is not empty.
- [ ] **Step 2:** → FAIL. **Step 3:** Implement. **Step 4:** → PASS.
- [ ] **Step 5: Commit** `Phase 0 Task 5: tenant connection factory, pool-reuse and RLS catalogue tests`.

### Task 6: API host — Serilog, ProblemDetails, correlation ID, tenant resolution, health

**Files:** Create Application `Common/Errors/{AppException,BusinessRuleException,NotFoundException,RequestValidationException}.cs`; Api `Program.cs`, `Hosting/{LoggingSetup,ProblemDetailsSetup,SaccoExceptionHandler,CorrelationIdMiddleware,TenantResolutionMiddleware,HealthSetup}.cs`, `Endpoints/{IEndpointModule,Surfaces}.cs`, `appsettings.json`; tests `tests/Sacco.Api.Tests/{ApiFactory,TestAuthHandler,TestEndpoints,HostTests}.cs`.

**Interfaces:**
- Errors: `AppException(string code, string title, int status)`; `BusinessRuleException(code, title)` → 422; `NotFoundException(code = "NOT_FOUND")` → 404; `RequestValidationException(IDictionary<string,string[]> errors)` → 400 code `VALIDATION_FAILED`.
- ProblemDetails always carry `code` and `traceId` (`Activity.Current?.Id ?? HttpContext.TraceIdentifier`); unknown exceptions → 500 code `INTERNAL_ERROR`, title "An unexpected error occurred", no exception text; `SaccoExceptionHandler : IExceptionHandler` logs unexpected exceptions itself (Error) and known ones at Information.
- `CorrelationIdMiddleware`: reads `X-Correlation-ID` if it matches `^[A-Za-z0-9._-]{1,64}$`, else generates `Guid.CreateVersion7().ToString("N")`; echoes it on the response; pushes `CorrelationId` into Serilog `LogContext`.
- `TenantResolutionMiddleware`: if the principal is authenticated and has claim `tenant_id` (a Guid), calls `TenantContext.Set`; never reads headers, route or body.
- `Surfaces`: `MapStaff(app)` → group `/api/v1` with `WithGroupName("staff")`; `MapMember(app)` → `/api/v1/me`, `"member"`; `MapPlatform(app)` → `/api/v1/platform`, `"platform"`. Staff and member groups `RequireAuthorization()` plus endpoint filter `RequireTenant` → 403 ProblemDetails `TENANT_REQUIRED` when the context has no tenant; unauthenticated → 401 ProblemDetails `AUTH_REQUIRED` (via `IAuthorizationMiddlewareResultHandler` or status-code pages writing ProblemDetails). Staff/member groups also get the `TransactionPerRequest` endpoint filter (unit of work around the handler; commits when the handler returns without exception).
- `public interface IEndpointModule { void Map(IEndpointRouteBuilder staff, IEndpointRouteBuilder member, IEndpointRouteBuilder platform); }` — `Program` maps every registered module into the three groups. Phase 0 registers none; tests register `TestEndpoints`.
- Health: `/health/live` (no dependencies, 200 `Healthy`) and `/health/ready` (opens the `sacco_app` data source and runs `SELECT 1`); anonymous; excluded from OpenAPI.
- Authentication in Phase 0: a policy scheme placeholder named `Bearer` with no handler wired until Phase 1A (requests are unauthenticated); tests replace it with `TestAuthHandler` reading headers `X-Test-User` and optional `X-Test-Tenant`. The test handler exists only in the test project.
- `ApiFactory : WebApplicationFactory<Program>`: environment `Testing`, connection string from `SACCO_TEST_APP`, registers `TestEndpoints`, the test scheme, and a Serilog sink that records events for assertions.

- [ ] **Step 1: Failing tests** (`HostTests`):
  - `unexpected_error_is_a_500_problem_without_internals_and_is_logged` — `/api/v1/test/boom` → 500, `application/problem+json`, `code` `INTERNAL_ERROR`, has `traceId`, body does not contain the exception message; one Error log event recorded.
  - `business_rule_is_422_with_its_code` — `/api/v1/test/rule` → 422 `TEST_RULE`.
  - `validation_is_400_with_field_errors` — `/api/v1/test/validate` → 400 `VALIDATION_FAILED`, `errors.name[0]` = `"Required"`.
  - `correlation_id_is_echoed_or_generated` — sent `abc-123` → echoed; sent `bad id!` → replaced by a 32-hex id; none → generated.
  - `tenant_endpoint_needs_a_principal_and_a_tenant` — no headers → 401 `AUTH_REQUIRED`; user without tenant → 403 `TENANT_REQUIRED`; user with tenant A → 200 and A's branches only.
  - `tenant_never_comes_from_the_query_or_headers` — user with tenant A plus `?tenant_id=B` and header `X-Tenant-Id: B` → still A's branches only.
  - `health_live_and_ready` — both 200; `/health/ready` against a data source with a wrong password → 503.
- [ ] **Step 2:** → FAIL. **Step 3:** Implement. **Step 4:** → PASS.
- [ ] **Step 5: Commit** `Phase 0 Task 6: API host with ProblemDetails, correlation ID, tenant resolution, health checks`.

### Task 7: OpenAPI per surface, JSON rules, compression, rate limiting

**Files:** Create Api `Hosting/{OpenApiSetup,JsonSetup,CompressionSetup,RateLimitingSetup}.cs`, `Json/DecimalStringConverter.cs`; tests `tests/Sacco.Api.Tests/{OpenApiTests,JsonTests,TransportTests}.cs`.

**Interfaces:**
- OpenAPI: documents `staff`, `member`, `platform` at `/openapi/{documentName}.json`, mapped only in `Development` and `Testing`; `ShouldInclude = d => d.GroupName == documentName` (no group → no document). Build-time generation into `src/Sacco.Api/openapi/` via `Microsoft.Extensions.ApiDescription.Server` (`OpenApiDocumentsDirectory`), committed.
- JSON (`ConfigureHttpJsonOptions`): `NumberHandling = JsonNumberHandling.Strict`; `DecimalStringConverter : JsonConverter<decimal>` writes `decimal` as a JSON string with invariant culture and no exponent, reads only strings (`"1250.00"`; a JSON number → `JsonException`), and handles `reader.HasValueSequence`. Enums as upper-case snake strings (`JsonStringEnumConverter` with `JsonNamingPolicy.SnakeCaseUpper`).
- Compression: Brotli then Gzip, `EnableForHttps = true`, MIME types include `application/json` and `application/problem+json`, level `Fastest`.
- Rate limiting: global partitioned fixed window — partition key `user:<sub>` when authenticated else `ip:<remote address>`; `PermitLimit` and `Window` from configuration `RateLimiting:PermitLimit` (default 600) and `RateLimiting:WindowSeconds` (default 60); rejection → 429 ProblemDetails `RATE_LIMITED` with `Retry-After`. Health endpoints are exempt.

- [ ] **Step 1: Failing tests:**
  - `each_document_holds_only_its_surface` — staff doc has `/api/v1/test/branches` and not `/api/v1/me/test/profile` or `/api/v1/platform/test/tenants`; member doc only the member path; platform doc only the platform path; the ungrouped `/api/v1/test/ungrouped` is in none.
  - `integers_are_integers_in_the_contract` — in the staff doc, the test `Page.totalCount` schema has `type: integer` and no `pattern`.
  - `money_round_trips_as_a_string` — POST `{ "amount": "1250.10" }` to `/api/v1/test/echo-money` → response `{ "amount": "1250.10" }`; `{ "amount": 1250.10 }` → 400.
  - `reads_a_decimal_string_split_across_segments` (unit, `JsonTests`) — a `Utf8JsonReader` over a two-segment `ReadOnlySequence<byte>` splitting `"1234567.89"` mid-number → `1234567.89m`.
  - `json_responses_are_compressed` — `Accept-Encoding: br` on a 2 KB JSON test response → `Content-Encoding: br`.
  - `too_many_requests_get_a_429_problem` — factory with `PermitLimit=2`: third call → 429 `RATE_LIMITED` with `Retry-After`; another user still gets 200.
- [ ] **Step 2:** → FAIL. **Step 3:** Implement; `dotnet build` writes `openapi/staff.json`, `member.json`, `platform.json` (empty path sets in production builds — no business endpoints yet).
- [ ] **Step 4:** → PASS. **Step 5: Commit** `Phase 0 Task 7: OpenAPI per surface, strict JSON with decimal strings, compression, rate limiting`.

### Task 8: ETags, If-Match and idempotency

**Files:** Create Api `Http/{ETags,ConditionalGetMiddleware,IdempotencyFilter}.cs`; Infrastructure `Idempotency/{IdempotencyRecord,IdempotencyRecordConfiguration,IdempotencyStore}.cs`, Application `Common/IIdempotencyStore.cs`; migration `<ts>_IdempotencyRecords.cs`; tests `tests/Sacco.Api.Tests/{ETagTests,IdempotencyTests}.cs`.

**Interfaces:**
- `ETags`: `string ForVersion(long version)` → `W/"<version>"`; `void RequireIfMatch(HttpContext http, long currentVersion)` → throws `AppException("PRECONDITION_REQUIRED", …, 428)` when the header is missing and `AppException("PRECONDITION_FAILED", …, 412)` when it doesn't match.
- `ConditionalGetMiddleware`: for `GET` 200 responses with a JSON body, sets `ETag` to the endpoint's value if present, else `W/"<base64url sha256 of body, first 16 bytes>"`; returns 304 with no body when `If-None-Match` matches (weak comparison); sets `Cache-Control: private` on API responses.
- Idempotency: endpoint filter enabled with `.RequireIdempotency()`; header `Idempotency-Key` (1–100 chars) required → else 400 `IDEMPOTENCY_KEY_REQUIRED`; table `sacco.idempotency_records` (tenant-owned, RLS): `id`, `tenant_id`, `key`, `method`, `path`, `request_hash` (SHA-256 hex of the body), `status_code`, `content_type`, `response_body` (text), `created_at`, `completed_at`; `UNIQUE (tenant_id, key)`. Flow: insert an in-progress row in its own transaction (a unique violation means another request holds the key → if completed and same method+path+hash, replay stored status/body with header `Idempotency-Replayed: true`; if completed and different method, path or hash → 422 `IDEMPOTENCY_KEY_REUSED`; if still in progress → 409 `IDEMPOTENCY_IN_PROGRESS`); run the handler; store status/body for status < 500 (4xx answers are stored and replayed, docs/13 §8); delete the row for 5xx so a retry can run. Records older than 24 hours may be purged (job comes later).
- `IIdempotencyStore` (Application) abstracts the table; `IdempotencyStore` (Infrastructure) implements it on `SaccoDbContext`.

- [ ] **Step 1: Failing tests:**
  - `get_has_an_etag_and_answers_304_when_unchanged` — `GET /api/v1/test/branches` → `ETag` weak; repeat with `If-None-Match` → 304, empty body.
  - `update_needs_a_matching_if_match` — `PUT /api/v1/test/branches/{id}`: none → 428 `PRECONDITION_REQUIRED`; `W/"0"` when the version is 1 → 412 `PRECONDITION_FAILED`; `W/"1"` → 200 and the next GET's ETag is `W/"2"`.
  - `post_without_a_key_is_rejected` → 400 `IDEMPOTENCY_KEY_REQUIRED`.
  - `a_replayed_key_returns_the_first_answer_and_creates_once` — two POSTs `/api/v1/test/branches` with the same key and body → both 201 with the same body, second has `Idempotency-Replayed: true`; one row in `branches`.
  - `the_same_key_with_another_body_is_refused` → 422 `IDEMPOTENCY_KEY_REUSED`.
  - `a_4xx_answer_is_stored_and_replayed` — duplicate code (422 `BR_CODE_TAKEN` from the test endpoint) with key K → replay of K returns the same 422.
  - `keys_are_per_tenant` — tenant A and tenant B each POST with key K → both 201, two branches.
- [ ] **Step 2:** → FAIL. **Step 3:** Implement; `dotnet ef migrations add IdempotencyRecords …` plus `SELECT sacco.enable_tenant_rls('sacco.idempotency_records');`.
- [ ] **Step 4:** → PASS (and the Task 5 catalogue test now covers `idempotency_records`).
- [ ] **Step 5: Commit** `Phase 0 Task 8: ETags, If-Match preconditions and idempotency records`.

### Task 9: Worker and IAM shells, CI and developer docs

**Files:** Modify `src/Sacco.Worker/Program.cs` (generic host, Serilog, starts and stops), `ci/github-ci.yml` (backend job), `docs/16-developer-setup.md` (§4 Backend), `docs/06-implementation-plan.md` (Phase 0 progress), `README.md` status line.

- [ ] **Step 1:** Backend CI job: install PostgreSQL 18 (PGDG), run `scripts/setup-db.sh` with password secrets, export `SACCO_TEST_OWNER`/`SACCO_TEST_APP`, `dotnet tool restore`, `dotnet build -warnaserror`, `dotnet test --solution Sacco.slnx`, check the committed OpenAPI documents are current (`git diff --exit-code -- src/Sacco.Api/openapi`), and on pull requests compare them with `main` using `oasdiff breaking` (fail on breaking changes).
- [ ] **Step 2:** docs/16 §4: SDK, `dotnet tool restore`, the two test environment variables, commands, where the OpenAPI documents are written; docs/06 Phase 0 progress with the exit criteria and their tests; README status.
- [ ] **Step 3:** `dotnet build -warnaserror && dotnet test --solution Sacco.slnx` → all PASS.
- [ ] **Step 4: Commit** `Phase 0 Task 9: worker shell, CI backend job, developer docs`.

### Task 10: Verification and handover

- [ ] **Step 1:** From the repo root with the test variables set: `dotnet build Sacco.slnx -warnaserror && dotnet test --solution Sacco.slnx && bash scripts/setup-db.sh` (the SQL RLS test still passes) → all exit 0.
- [ ] **Step 2:** Map each exit criterion to its passing test in docs/06: EF + RLS (Task 4), C#/TS calendar fixture (Task 3), pool reuse and catalogue (Task 5).
- [ ] **Step 3:** Final whole-branch review (executing-plans), one fix pass, ledger, commit, merge `--no-ff` into `main`, push when GitHub access works.

---

## Not in this phase

IAM (token issuance and validation, Phase 1A), business endpoints (the staff contract in Sacco-UI is implemented module by module from Phase 1), Hangfire and jobs, outbox, audit log, Dapper (the connection factory is ready for it), the OTLP log sink, Data Protection key persistence (Phase 1A, with the IAM keys).
