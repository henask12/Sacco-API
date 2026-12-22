# Keep the stack, tighten its seams first

The stack is still the right choice in December 2026. **.NET 10 is the current LTS (patch 10.0.16, 8 December 2026) and is supported until 14 November 2028.** .NET 11 shipped on 10 November 2026 as an STS release whose support ends on the same day, so moving to it brings breaking changes and no extra support. EF Core 10 and the Npgsql 10 provider are stable, and EF 10's named query filters finally let a tenant filter and a soft-delete filter coexist. The problems are at the seams where two sound decisions meet, and six of them need fixing before Phase 0/1A code:

1. **The IAM plan rotates refresh tokens on every use, which the FAPI 2.0 Security Profile forbids for its clients.** The plan also predates RFC 10070's November 2026 rule that a client assertion's `aud` must be the issuer and nothing else.
2. **Row-level security is set per connection, and the policy throws or leaks under pooling.** It should be set per transaction with `set_config(..., true)` and a policy that fails closed.
3. **Rounding can disagree between the database and C#.** PostgreSQL rounds midpoints away from zero, C# `Math.Round` defaults to banker's rounding, and tenants can pick either mode.
4. **Hangfire runs inside IIS, where idle timeouts and recycling stop it.**
5. **Two libraries changed status.** QuestPDF became source-available with a public-sector exclusion, and NetArchTest has been abandoned since 2021.
6. **Accounts should always pin the product version they were opened on.**

Building your own FAPI 2.0 authorization server is feasible. FAPI 2.0 is a narrow profile, and the .NET 10 base class library plus Microsoft.IdentityModel cover the cryptography. It is still the riskiest workstream for one developer, and without Docker it needs a public staging host so the OpenID Foundation conformance suite can test it. From Apache Fineract/Mifos:

- **Copy** the business date, the close-of-business steps, the idempotency command store, the outbox and the guarantor model.
- **Avoid** database-per-tenant, running balances computed later by a batch job, and two parallel loan engines.
- **Build** what Fineract lacks for SACCOs.

## .NET 10 LTS stays the base while the libraries around it shift

### Skip .NET 11 and plan the .NET 12 migration window

Microsoft's support table settles the version question. **.NET 10 LTS (released 11 November 2025) and .NET 11 STS (released 10 November 2026) both reach end of support on 14 November 2028.** STS releases now get 24 months instead of 18. .NET 8 and .NET 9 both went out of support on 10 November 2026, so any server still on them is unpatched today ([.NET Support Policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)). .NET 11 also makes **OpenAPI 3.2 the default** and raises the x86/x64 baseline to **x86-64-v2** ([InfoQ](https://infoq.com/news/2026/11/dotnet-11-release)). EF Core 11 "requires the .NET 11 runtime" ([EF Core 11 what's new](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-11.0/whatsnew)). Staying on 10.0.x with monthly patches is correct. If the annual cadence holds, .NET 12 LTS arrives around November 2027 (the date is inferred, not confirmed). That leaves roughly a year to upgrade every on-premise SACCO install, so plan the scripted install and efbundle tooling to handle runtime upgrades. Before that move, check old branch servers' CPUs against x86-64-v2. Also check the unverified reader reports of a .NET 11 decimal conversion change against Microsoft's compatibility list.

EF Core 10 brings the feature this design needs most. **Named query filters** let `HasQueryFilter("Tenant", …)` and `HasQueryFilter("SoftDelete", …)` coexist, and `IgnoreQueryFilters(["SoftDelete"])` turns off only soft delete. In EF 10, a second *unnamed* `HasQueryFilter` call silently overwrites the first ([Microsoft Learn: Global Query Filters](https://learn.microsoft.com/en-us/ef/core/querying/filters)). Microsoft now recommends complex types with JSON mapping and struct support over owned entities. EF 10 also stops wrapping all migrations in one transaction ([What's New in EF Core 10](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew)).

The Npgsql EF provider is at **10.0.3**. It maps `ToJson()` complex types to `jsonb` and translates `Guid.CreateVersion7()` to PostgreSQL 18's `uuidv7()` ([Npgsql EF Core 10.0 release notes](https://www.npgsql.org/efcore/release-notes/10.0.html)). The underlying ADO.NET driver has breaking changes that reach past EF:

- **`date`/`time` columns now come back as `DateOnly`/`TimeOnly` from non-generic reads.** This affects Dapper report queries and Hangfire.PostgreSql.
- **TLS now validates only against the root CA you supply**, not the system store ([Npgsql 10.0 release notes](https://www.npgsql.org/doc/release-notes/10.0.html)).

For deployment without containers, use a self-contained migration bundle (efbundle) per runtime ID, run once with a privileged identity. Since EF 9 it takes a database-wide migration lock and throws on pending model changes, so add `dotnet ef migrations has-pending-model-changes` to CI ([Microsoft Learn: Applying migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)).

### QuestPDF is the stack's only live licensing exposure

| Component | Status, December 2026 | Verdict |
|---|---|---|
| QuestPDF 2026.9.2 | Community License v3.0 since 6 Jul 2026: free only under US$1M revenue; public sector and listed companies excluded | Budget Professional (US$1,999) or isolate behind an interface |
| Hangfire 1.8.25 + Hangfire.PostgreSql 1.21.1 | Core LGPL, in maintenance mode; storage is a community package, last released Feb 2026 | Keep, in a separate worker host; Quartz.NET 4.10 as fallback |
| FluentValidation 12.2.0 | Apache-2.0; its ASP.NET auto-validation package is unsupported | Keep, call validators manually |
| Serilog.AspNetCore 11.0.1 | Apache-2.0, net10/net11 | Keep, add an OTLP sink |
| ClosedXML 0.105.1 | MIT, one stable release in 14 months | Keep, pin, test exports |
| xUnit v3 4.0.0 | Microsoft.Testing.Platform (MTP) v2 is the default; full test-case parallelization | Keep, turn off parallelization for DB tests |
| Respawn 7.0.0 | Apache-2.0 | Keep |
| NetArchTest.Rules 1.3.2 | Last updated May 2021 | Replace with ArchUnitNET 0.13.5 |
| FluentAssertions v8 | US$129.95 per developer per year | Drop; use AwesomeAssertions or Shouldly |
| TickerQ, MassTransit v9, AutoMapper 15+/MediatR 13+, Polly next major | Commercial or fee-bearing | Do not adopt |

**QuestPDF's Community License v3.0, effective 6 July 2026, is "a source-available commercial license, not OSI-approved".** It is free only for businesses under US$1,000,000 consolidated annual revenue, and **public-sector entities and publicly traded companies are ineligible regardless of revenue** ([QuestPDF Community License](https://www.questpdf.com/license/community.html)). The licensee is the entity that "owns, controls, commercially uses, or gets the primary benefit from" the application ([QuestPDF License Selection Guide](https://www.questpdf.com/license/guide.html)). In on-premise installs, that wording could make each SACCO the licensee, and a state-affiliated cooperative union would be excluded outright. **Professional costs from US$1,999 per legal entity**: it is perpetual, covers unlimited developers and servers, and allows on-premise redistribution ([QuestPDF pricing](https://questpdf.com/pricing.html)). The cheapest safe move is to put statements and certificates behind an `IStatementRenderer` interface, budget one Professional licence for the vendor entity, and get QuestPDF's answer on the on-premise licensee question in writing. Free alternatives such as PDFsharp/MigraDoc were not verified.

**NetArchTest.Rules was last updated on 23 May 2021** ([NuGet](https://www.nuget.org/packages/NetArchTest.Rules)). **ArchUnitNET 0.13.5** (26 October 2026, Apache-2.0) is actively released and has a dedicated xUnit v3 package ([NuGet](https://www.nuget.org/packages/TngTech.ArchUnitNET)). The architecture document's "NetArchTest or ArchUnitNET" should become ArchUnitNET. Its "Shouldly (or FluentAssertions with a commercial licence)" should become Shouldly or **AwesomeAssertions**, the Apache-2.0 fork, which reached 9.6.0 in August 2026 and promises its licence "will never change" ([NuGet](https://www.nuget.org/packages/awesomeassertions)). FluentAssertions v8 costs $129.95 per developer per year ([InfoQ](https://www.infoq.com/news/2025/01/fluent-assertions-v8-license)).

Four tempting additions are now commercial:

- **TickerQ** moved to a source-available licence. It is free under US$5M revenue, with eligibility re-certified every 12 months ([NuGet](https://feed.nuget.org/packages/TickerQ)).
- **MassTransit v9** requires a commercial licence key ([Massient](https://masstransit.massient.com/)).
- **AutoMapper v15+ and MediatR v13+** went dual-licensed on 2 July 2025 ([Jimmy Bogard](https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/)).
- **Polly's next major version** charges US$20 per month per organization for *direct* references from 16 November 2026. Use through `Microsoft.Extensions.Http.Resilience` is exempt ([The Polly Project](https://www.thepollyproject.org/2026/07/14/polly-osmf-announcement.html)).

For telebirr or bank integrations, use `Microsoft.Extensions.Http.Resilience`. Add a CI licence audit, because the TickerQ and Polly changes arrived in releases that a routine package update would pull in.

### Hangfire stays, but leaves the IIS process

Hangfire is a defensible choice that sits in the wrong host. **Hangfire 1.8.25 (28 August 2026) is a maintenance release with no published roadmap** ([Hangfire blog](https://www.hangfire.io/blog/2026/08/28/hangfire-1.8.25.html)). The core is LGPL-3.0 and free for commercial use, but **PostgreSQL is not a first-party storage** ([Hangfire pricing](https://hangfire.io/pricing)). Hangfire.PostgreSql is a volunteer package: version 1.21.1 shipped on 11 February 2026 and declares a dependency on Npgsql ≥ 6.0.11 ([NuGet](https://www.nuget.org/packages/Hangfire.PostgreSql)). No one has published a compatibility statement for Npgsql 10, so integration-test it against the `DateOnly` and root-CA changes before go-live. If it becomes a problem, **Quartz.NET 4.10.0** (11 December 2026, Apache-2.0, targets net10.0 and net11.0) is the fully free fallback ([NuGet](https://www.nuget.org/packages/Quartz)).

ADR-011 hosts the Hangfire server in the API process and depends on IIS AlwaysRunning. **IIS idles an app after 20 minutes by default and starts it on demand. For apps that host background work, Microsoft suggests "using a Windows Service instead of IIS hosting"** ([Microsoft Learn: IIS advanced configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/iis/advanced)). Split the deployable into two hosts that share the same Application and Infrastructure assemblies:

- an API that only enqueues jobs;
- a worker running the Hangfire server as a Windows Service or a systemd unit.

Interest accrual and end-of-day jobs then stop depending on app-pool recycling. Restarts and hard kills still re-run work, so the existing `job_runs (tenant_id, job_name, business_date)` uniqueness remains the real guard. One advantage over Fineract is worth keeping: Fineract's in-memory Quartz scheduler loses missed fires unless explicitly configured otherwise ([Fineract batch-jobs.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/batch-jobs.adoc)), while Hangfire persists its schedule.

### Six framework defaults will bite without explicit settings

- **Error logging.** An `IExceptionHandler` that handles an exception now suppresses the middleware's exception log ([What's new in ASP.NET Core 10](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0)). Without a log call inside the handler, unexpected 500s disappear from Serilog.
- **OpenAPI document filtering.** The default `ShouldInclude` puts **endpoints without a group name into every document**, and the OpenAPI endpoint "doesn't check authorization by default" ([Microsoft Learn: Generate OpenAPI documents](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi)). The staff, member and platform documents need a strict `GroupName == DocumentName` check. Otherwise, an untagged staff endpoint leaks into the member contract that the frontend's sample data is built from.
- **Integer types in the contract.** Under the web default number handling, integers are emitted with a digits `pattern` instead of `type: integer` ([What's new in ASP.NET Core 10](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0)). Set `Strict` and give money an explicit string converter.
- **JSON converters.** Input JSON is now parsed through a PipeReader, and **custom `JsonConverter`s that ignore `HasValueSequence` can lose data** (same source). The Money and Ethiopian-date converters need tests with segmented input.
- **Validation.** The built-in `AddValidation` handles DataAnnotations on Minimal APIs. FluentValidation's own docs call its ASP.NET auto-validation package "no longer supported" and recommend calling `ValidateAsync` manually ([FluentValidation docs](https://docs.fluentvalidation.net/en/latest/aspnet.html)).
- **Proxy and key settings.** `ForwardedHeadersOptions.KnownNetworks` is obsolete ([Breaking changes in ASP.NET Core 10](https://learn.microsoft.com/en-us/aspnet/core/breaking-changes/10/overview)). The Data Protection key ring must be persisted ([Microsoft Learn: Linux with Nginx](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/linux-nginx)). Explicitly persisting the key ring "deregisters the default key encryption at rest mechanism", so you must call `ProtectKeysWithCertificate` or DPAPI yourself ([Microsoft Learn: Key encryption at rest](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-encryption-at-rest)).

For logging, keep Serilog and add an OTLP sink. A June 2026 migration guide recommends this "Route A" over removing Serilog ([Start Debugging](https://startdebugging.net/2026/06/migrate-from-serilog-to-opentelemetry-logging-in-dotnet-11/)).

For tests, xUnit v3 4.0.0 turns on **full test-case parallelization**, and VSTest via MTP "is no longer supported… on .NET 10 SDK" without a `global.json` change ([xUnit v3 4.0.0](https://xunit.net/releases/v3/4.0.0)). Put database tests in their own project with parallelization off, because one shared local PostgreSQL plus Respawn resets would fail at random.

### Pin PostgreSQL 18 now and decide on 19 at go-live

ADR-002 says "PostgreSQL 16 or later" and also "all environments use the same major version". The developer setup installs 16. The landscape has moved:

- **PostgreSQL 19 shipped on 19 November 2026.** It adds `INSERT … ON CONFLICT DO SELECT` and faster foreign-key checks, which made bulk inserts nearly twice as fast in testing ([PostgreSQL 19 release](https://postgresql.org/about/news/postgresql-19-released-3449)).
- PostgreSQL 18 added temporal primary keys and foreign keys ([PostgreSQL docs: temporal tables](https://www.postgresql.org/docs/current/ddl-temporal-tables.html)).
- The Npgsql EF 10 provider supports PostgreSQL 18 features such as `uuidv7()` and virtual generated columns ([Npgsql EF Core 10.0 release notes](https://www.npgsql.org/efcore/release-notes/10.0.html)).

A single developer cannot test a matrix running from 16 to 19. Replace "16 or later" with one pinned major, **18**, in every environment. Run CI against 19 as well, and choose the production major in Phase 10, when 19 will have several minor releases behind it. Check which majors the chosen Ethiopian hosting provider actually offers; that was not researched.

## Tenant isolation needs a per-transaction setting and fail-closed policies

The architecture document proposes the policy `tenant_id = current_setting('app.tenant_id')::uuid`. It sets the value with an interceptor that runs `set_config(..., false)` when the connection opens and "resets it on return to the pool", or alternatively uses `SET LOCAL`. This design has three distinct failure modes.

**First, connection reset.** Npgsql resets pooled connections with `DISCARD ALL`, sent lazily with the first statement after reuse ([Npgsql performance docs](https://www.npgsql.org/doc/performance.html)), so a session-level setting survives plain pooling. Three things break that guarantee:

- `No Reset On Close` trades the reset for speed "at the cost of leaking state" ([Npgsql connection string parameters](https://www.npgsql.org/doc/connection-string-parameters.html)).
- **A connection closed inside an uncommitted `TransactionScope` returns to the pool without any reset.** The reported case leaked `SET ROLE`, and the issue has no fix ([npgsql/npgsql#4451](https://github.com/npgsql/npgsql/issues/4451)).
- Under PgBouncer's transaction mode, a session `SET` is "effectively random" ([Start Debugging, Oct 2026](https://startdebugging.net/2026/10/how-to-set-postgresql-session-parameters-on-every-ef-core-connection-with-npgsql/)).

The failure is silent: "No error. No exception. Just incorrect data." ([DEV](https://dev.to/m_zinger_2fc60eb3f3897908/why-tenant-context-must-be-scoped-per-transaction-3aop)).

**Second, the empty-string trap.** After a transaction that used `set_config(..., true)` ends, the setting reads as `''`, not NULL. **The policy's `''::uuid` cast then raises SQLSTATE 22P02 intermittently under load.** The fix is `NULLIF(current_setting('app.tenant_id', true), '')::uuid`, which makes a missing tenant match no rows ([DEV](https://dev.to/wenceslaudev/postgres-rls-multi-tenancy-two-traps-that-silently-disable-your-policies-5gn8)).

**Third, query plans.** Tom Lane confirms that the RLS filter "is required to be enforced before any user-provided condition" unless the user's operator is leakproof, and he calls RLS "a performance killer in multiple ways" ([pgsql-bugs](https://www.postgresql.org/message-id/2692148.1748637435@sss.pgh.pa.us)). Supabase measured three fixes ([Supabase](https://supabase.com/docs/guides/troubleshooting/rls-performance-and-best-practices-Z5Jjwv)):

| Fix | Before | After |
|---|---|---|
| Index the policy column | 171 | under 0.1 |
| Wrap the function call in `(select …)` so it is evaluated once | 179 | 9 |
| Add an explicit filter alongside the policy | 171 | 9 |

### The recommended pattern

The tenant should be scoped to the transaction.

- **Setting the tenant.** A `DbTransactionInterceptor` overrides both `TransactionStarted` and `TransactionStartedAsync`. EF calls whichever matches the API in use, so overriding only one lets queries slip through ([Start Debugging](https://startdebugging.net/2026/10/how-to-set-postgresql-session-parameters-on-every-ef-core-connection-with-npgsql/)). The interceptor runs `SELECT set_config('app.tenant_id', @t, true)` on the same transaction. Use `set_config` rather than `SET LOCAL`, because `SET` cannot take a bind parameter.
- **Unit of work.** Every request and job runs inside an explicit transaction, reads included (`BEGIN READ ONLY` is fine), so there is always a transaction to scope the setting to.
- **The policy.** A `STABLE` function `app.current_tenant_id()` returns the `NULLIF` form. The policy reads `USING (tenant_id = (SELECT app.current_tenant_id()))` with the same `WITH CHECK`. Always cast the setting to the column type, never the column to text.
- **The EF filter stays.** The named `Tenant` query filter gives the planner an equality on `tenant_id`. RLS remains the backstop for Dapper and raw SQL, which bypass EF filters.
- **Raw SQL path.** Dapper gets an `ITenantConnectionFactory` that opens a connection, begins a transaction and sets the tenant before handing the connection over.
- **Pool settings.** Ban `TransactionScope`, keep `Multiplexing` and `No Reset On Close` off, and put no transaction-mode pooler in front of the database.
- **Jobs.** A job that loops over tenants creates a fresh `DbContext` and transaction for each tenant.

### Roles, constraints and tests

Roles decide whether any of this applies. **Superusers and `BYPASSRLS` roles always bypass row security, and table owners bypass it unless `FORCE ROW LEVEL SECURITY` is set. Foreign-key and unique checks "always bypass row security"** ([PostgreSQL docs: Row Security Policies](https://www.postgresql.org/docs/current/ddl-rowsecurity.html)). Tests run as a superuser or owner pass falsely ([Bytebase](https://www.bytebase.com/blog/postgres-row-level-security-footguns/)). Use three roles:

| Role | Attributes | Used by |
|---|---|---|
| `sacco_app` | `NOSUPERUSER NOBYPASSRLS`, owns nothing | All request handlers |
| `sacco_owner` | Owns all objects | Migrations only |
| `sacco_system` | `BYPASSRLS` | Cross-tenant workers only (below) |

The cross-tenant workers are the Hangfire storage, the outbox relay and reconciliation. Hangfire.PostgreSql opens its own connections, so its schema must be reachable by `sacco_system` and invisible to `sacco_app`.

The design already uses composite `(tenant_id, id)` foreign keys and tenant-scoped unique keys. Those are what close the covert channel that RLS leaves open, because a global unique index leaks whether a value exists in another tenant ([Bytebase](https://www.bytebase.com/blog/postgres-row-level-security-footguns/)). Two more rules:

- Create every view `WITH (security_invoker = true)`.
- Run backups with `row_security = off`. Backups then fail loudly instead of silently omitting rows ([PostgreSQL docs](https://www.postgresql.org/docs/current/ddl-rowsecurity.html)).

The isolation test suite should check three layers against a locally installed PostgreSQL, using one database per run cloned from a template:

- **Catalog test.** Every table with a `tenant_id` has RLS enabled and forced and has a policy. Every foreign key and unique index includes `tenant_id`. `sacco_app` has neither `rolsuper` nor `rolbypassrls`.
- **Behaviour test, run as `sacco_app`.** With tenant A set, tenant B's rows return zero, updates to them affect zero rows, and an insert naming B fails with 42501. With no tenant set, every table returns zero rows. A run with `IgnoreQueryFilters()` proves that RLS alone isolates.
- **Pool-reuse test.** Run tenant A, then tenant B, on a pool capped at one connection to catch leaked settings.

The pooled model is the right call despite Tom Lane's warning. Fineract avoids the whole problem with a database per tenant ([Fineract system.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/system.adoc)). At SACCO volumes, however, the explicit EF filter plus indexes that lead with `tenant_id` remove most of the planner cost. One migration run and one connection pool matter more to a one-person operation than physical isolation. A banking multi-tenancy guide describes the pooled model as "less suitable for banking without additional controls", recommends RLS as the backstop, and advises "plan for the largest tenant, not the average" ([Crassula](https://crassula.io/guides/banking-multi-tenancy/)). That last point argues for an escape hatch: a tenant registry entry with an optional dedicated connection string, like the per-tenant connection fields Fineract carries ([FineractPlatformTenantConnection.java](https://github.com/apache/fineract/blob/develop/fineract-core/src/main/java/org/apache/fineract/infrastructure/core/domain/FineractPlatformTenantConnection.java)).

## Money needs one rounding owner and a ledger that locks in order

### The rounding mismatch is real, small and silent

When a value has more decimal places than its column allows, **PostgreSQL silently rounds it to the declared scale, and `numeric` "rounds ties away from zero"** ([PostgreSQL docs: numeric types](https://www.postgresql.org/docs/current/datatype-numeric.html)). `round(numeric, int)` also breaks ties away from zero ([PostgreSQL math functions](https://www.postgresql.org/docs/current/functions-math.html)). **C# `Math.Round(decimal)` and `Math.Round(decimal, int)` default to `MidpointRounding.ToEven`** ([Microsoft Learn: Math.Round](https://learn.microsoft.com/en-us/dotnet/api/system.math.round?view=net-10.0)). ADR-005 rounds "with the tenant's rounding mode", and master data offers `HalfUp` or `HalfEven`. That creates three silent divergences:

- A parameterless `Math.Round` call in a `HalfUp` tenant quietly applies banker's rounding.
- Any value with more than two decimals that reaches a `numeric(18,2)` column is rounded by PostgreSQL away from zero, whatever the tenant chose. For example, 0.125 is stored as 0.13, while C#'s default gives 0.12.
- SQL reports that call `round()` disagree with C# results in every `HalfEven` tenant.

Each case costs one santim. The cost is reconciliation breaks that are miserable to trace.

The fix is a single owner:

- **One `MoneyRounding` service** takes the tenant's mode and always passes `MidpointRounding` explicitly. Define `HalfUp` as `AwayFromZero`, which also matches PostgreSQL for negative amounts.
- **A banned-API analyzer rule** forbids the parameterless overloads.
- **The posting engine rejects any amount with a scale above 2** instead of letting column coercion decide a cent. A `CHECK` constraint cannot catch this, because coercion runs first.
- **No money rounding in SQL.** If reports need it, either limit them to `AwayFromZero` or ship an `app.round_half_even` function tested against C# on midpoint values.
- **Accruals stay at `numeric(18,6)`.** Round once at posting, and send the residue to a rounding-difference GL account.

One gap remains. No source was found on Ethiopian regulator or cooperative-agency rounding rules for interest and penalties. Confirm them with auditors before choosing a default mode.

Keep `numeric(18,2)` with `decimal`. Do not switch to TigerBeetle-style integer minor units: PostgreSQL's documentation calls `numeric` "especially recommended for storing monetary amounts" ([PostgreSQL docs](https://www.postgresql.org/docs/current/datatype-numeric.html)). What carries over from TigerBeetle is the discipline of a fixed scale per asset, since changing a scale later means creating a new ledger ([TigerBeetle: Data Modeling](https://docs.tigerbeetle.com/coding/data-modeling/)). Set precision by convention, because an unconstrained `numeric` accepts NaN, Infinity and more scale than `System.Decimal` can hold. Wrap division and averages in `round(expr, 6)` in report views. Keep money as JSON strings via `JsonNumberHandling.WriteAsString` ([Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.text.json.serialization.jsonnumberhandling)), documented as `type: string` in the contract.

### The ledger design is sound; five mechanics need tightening

Several parts of the current design match what every modern ledger converges on:

- a single posting engine;
- a deferred Σdebit = Σcredit trigger;
- no UPDATE or DELETE grants on journal tables;
- reversal entries instead of edits;
- balance rows updated in the same transaction as the journal.

Modern Treasury treats mutable business objects as a presentation layer over immutable ledger transactions ([Modern Treasury](https://www.moderntreasury.com/journal/enforcing-immutability-in-your-double-entry-ledger)). Square's Books keeps journal and book entries append-only, with a version counter per book ([Square Books](https://developer.squareup.com/blog/books-an-immutable-double-entry-accounting-database-service/)). pgledger reaches **about 10,600 transfers per second** in pure PostgreSQL on a laptop ([pgledger](https://github.com/pgr0ss/pgledger)). The deferred row-level constraint trigger is also the only deferrable form PostgreSQL allows: constraint triggers must be `AFTER ROW`, and transition tables are not permitted on them ([PostgreSQL CREATE TRIGGER](https://www.postgresql.org/docs/current/sql-createtrigger.html)). Add `BEFORE UPDATE/DELETE` and `BEFORE TRUNCATE` triggers so owner or migration mistakes also fail.

**1. Lock order.** PostgreSQL's "best defense against deadlocks" is acquiring locks "in a consistent order" ([PostgreSQL explicit locking](https://www.postgresql.org/docs/current/explicit-locking.html)). Sort account IDs in C#, lock with `ORDER BY account_id FOR NO KEY UPDATE` (which does not block foreign-key `KEY SHARE` locks), and retry the whole transaction with the same idempotency key on SQLSTATE 40P01 or 40001. Npgsql maps those errors to `DbUpdateConcurrencyException` only in provider 11 ([Npgsql concurrency docs](https://www.npgsql.org/efcore/modeling/concurrency.html)), which requires .NET 11, so on .NET 10 inspect `PostgresException.SqlState` yourself.

**2. Hot GL accounts.** If `gl_balances` is updated inline on every posting, teller cash, loan-portfolio control and interest income become a single queue that serializes every writer. Update member sub-ledger balances inline, because that is where no-overdraft and hold rules live. Derive GL control balances from journal lines at end of day, and reconcile them daily. This does not repeat Fineract's mistake. Fineract computes journal running balances afterwards in a batch job ([Fineract running-balance service](https://github.com/apache/fineract/tree/develop/fineract-accounting/src/main/java/org/apache/fineract/accounting/journalentry/service)), which leaves a window where balances are stale. Here every balance that drives a decision is transactional, and only reporting aggregates are deferred. Fineract's addition of a journal-aggregation job in 2025–26 ([journal-entry-aggregation.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/features/journal-entry-aggregation.adoc)) shows that querying raw journals at volume eventually hurts, so plan daily GL snapshots from the start.

**3. Versioned balances and holds.**
- **Versioned balances.** Store `account_version` alongside `balance_after` on every sub-ledger posting, as pgledger does with previous balance, current balance and version ([pgledger](https://github.com/pgr0ss/pgledger)). Statements and "balance as of" queries then need no re-summing.
- **Holds.** TigerBeetle checks balance limits *pessimistically* against posted plus pending amounts, so a later post cannot break the limit ([TigerBeetle: Two-Phase Transfers](https://docs.tigerbeetle.com/coding/two-phase-transfers/)). The design's single `saving_holds` table, covering manual, legal and pledge holds, is already cleaner than Fineract's two parallel hold mechanisms. It needs the same rule: check available = ledger − holds under the same row lock when a hold is placed, add `expires_at`, and resolve a hold with new rows, never updates.

**4. Duplicate defences.**
- **On the journal itself:** add `UNIQUE (tenant_id, source_type, source_id, event_code)` to `journal_entries`, so one disbursement can never post twice even under different idempotency keys. Add `UNIQUE (tenant_id, reversal_of_id)` so an entry is reversed only once.
- **On the idempotency table:** today it is `(tenant_id, key, request_hash, response, created_at)`. It needs a status, the command type, an expiry and a journal pointer. Brandur's reference design returns 409 for a key still in flight or reused with different parameters ([brandur.org](https://brandur.org/idempotency-keys)).
- **Claim before executing:** Fineract's new command pipeline claims the key with a unique insert *before* executing, so "the command itself can never run twice". It reads keys from headers only ([Fineract idempotency.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/idempotency.adoc)).
- **Atomic commit:** because the key and the journal commit together, recovery points are needed only for external side effects, and those go through the outbox. PostgreSQL 19's `ON CONFLICT DO SELECT` collapses the claim into one statement ([PostgreSQL 19 release](https://postgresql.org/about/news/postgresql-19-released-3449)).
- **Retention:** keep keys for days, not Stripe's 24 hours, because tellers retry and branches sync late.

**5. Period close, clearing checks and partitioning.**
- **Period close.** The posting engine takes `FOR SHARE` on the open period row. Closing takes `FOR UPDATE`, which waits for in-flight postings and then blocks new ones.
- **Clearing accounts.** Stripe's insight is that "intermediate (clearing) pipes are empty" at steady state, so a non-zero clearing balance exposes a missing or wrong transaction "with a simple query" ([Stripe](https://stripe.dev/blog/ledger-stripe-system-for-tracking-and-validating-money-movement)). Nightly zero checks on the mobile-money, payroll check-off, Iqub pool and suspense accounts are the cheapest reconciliation a single developer can run.
- **Partitioning.** Start unpartitioned. Primary keys on a partitioned table must include the partition key ([PostgreSQL partitioning](https://www.postgresql.org/docs/current/ddl-partitioning.html)), so the journal's keys must allow for it later.

### Product versions: keep the exclusion constraint, use half-open ranges

Effective-dated product versions should keep the `EXCLUDE USING gist` constraint, with one change: switch from `daterange(..., '[]')` to half-open `[)` ranges. PostgreSQL 18's `WITHOUT OVERLAPS` also requires `btree_gist` ([PostgreSQL docs](https://www.postgresql.org/docs/current/ddl-temporal-tables.html)). Npgsql's fluent API for it ships only in provider 11, which needs .NET 11 ([Npgsql temporal constraints](https://www.npgsql.org/efcore/misc/temporal-constraints.html)), and `UPDATE … FOR PORTION OF` is absent from the released PostgreSQL 19 `UPDATE` syntax ([PostgreSQL 19 UPDATE](https://www.postgresql.org/docs/19/sql-update.html)). Write the constraint in raw migration SQL. Change a rate by shrinking the old row before inserting the new one, in a single transaction.

## FAPI 2.0 forbids the refresh-token rotation in our IAM plan

### What the profile demands of an authorization server

The **FAPI 2.0 Security Profile became Final on 22 February 2025** ([FAPI 2.0 SP Final](https://openid.net/specs/fapi-security-profile-2_0-final.html)). It narrows OAuth to a small, strict subset:

- **Clients.** Confidential clients only, authenticated with `private_key_jwt` or mTLS. The client assertion's `aud` must be the issuer.
- **Authorization requests.** PAR is mandatory and authenticated, PKCE S256 is required, and `response_type=code` is the only response type. The response returns `iss` per RFC 9207.
- **Tokens.** Every access token is sender-constrained by DPoP or mTLS. With DPoP, the authorization code must be bound to the DPoP key.
- **Lifetimes.** Authorization codes last **at most 60 seconds**, and `request_uri` expires in under 600 seconds.
- **Algorithms.** PS256, ES256 or EdDSA only.
- **Browser exposure.** No CORS on the authorization endpoint.

The OIDF implementer's guide adds three points: conformance tests enforce the issuer-only `aud`, `client_id` must not be confusable with a user `sub`, and "refresh token rotation should be removed unless used for infrastructure migration or similar" ([OIDF Implementer's Guide](https://openid.net/implementers-guide-fapi-2-final-vs-implementers-draft-2/)). This narrowness is what makes building in-house feasible. You implement one flow, two client-authentication methods and one response type, and refuse everything else.

### The refresh-token decision flips

Today, `15-iam.md` §7, FR-IAM-004 and the architecture document all specify refresh tokens that are "rotated on every use; reuse of an old token revokes the whole token family and session; DPoP-bound". **FAPI 2.0 §5.3.2.1 says the authorization server "shall not use refresh token rotation except in extraordinary circumstances", and if it does, it must allow a time-limited retry with the old token** ([FAPI 2.0 SP Final](https://openid.net/specs/fapi-security-profile-2_0-final.html)). RFC 9449 §5 adds that **confidential clients' refresh tokens are not DPoP-bound, because client authentication already sender-constrains them** ([RFC 9449](https://www.rfc-editor.org/rfc/rfc9449.html)). Rotation is one of two options RFC 9700 offers for *public* clients ([RFC 9700](https://www.rfc-editor.org/rfc/rfc9700.html)). OWASP ASVS 10.4.8 still requires an absolute expiry ([OWASP ASVS 5.0 V10](https://github.com/OWASP/ASVS/blob/master/5.0/en/0x19-V10-OAuth-and-OIDC.md)).

For the staff app and portal BFFs, which are confidential `private_key_jwt` clients, refresh tokens should work like this:

- Each token is **non-rotating**, opaque, 256-bit and stored hashed.
- It is bound to the client and the grant, and usable only together with a client assertion.
- **Idle timeout is tracked server-side** as `last_used_at` on the grant row instead of through rotation.
- **Absolute expiry is unchanged** at 10 hours for staff and 12 hours for members.
- **Revocation** happens on logout, session end, tenant suspension and password change.

Rotation with reuse detection survives only as the policy for a non-FAPI public-client profile. node-oidc-provider always rotates public, non-sender-constrained clients and revokes the whole grant when a consumed token reappears ([node-oidc-provider defaults.js](https://github.com/panva/node-oidc-provider/blob/main/lib/helpers/defaults.js)). The "refresh token replay" attack test in §15 then changes meaning: a refresh without a valid client assertion must fail.

My inference, not a sourced finding: rotation inside a BFF that serves concurrent requests also produces false reuse alarms that log staff out mid-shift, which is the problem FAPI's grace-window note acknowledges.

### RFC 10070 rewrites the client-assertion validator

**RFC 10070 (November 2026) requires a client-authentication JWT's `aud` to be the issuer identifier "as its sole value". The token endpoint URL "MUST NOT be used", and the rule applies at the PAR endpoint too.** An explicit `typ` of `client-authentication+jwt` SHOULD be used, but servers should not reject untyped JWTs ([RFC 10070](https://www.rfc-editor.org/rfc/rfc10070.html)). It fixes the Stuttgart "audience injection" attack ([IACR ePrint 2025/629](https://eprint.iacr.org/2025/629)). The OAuth Security BCP update draft adds three client-side threats: cross-toolkit account takeover, cross-user session fixation and shared consent in brokered OAuth ([draft-ietf-oauth-security-topics-update-03](https://datatracker.ietf.org/doc/html/draft-ietf-oauth-security-topics-update-03)). The validator should:

- accept `aud` only as the issuer string;
- reject the token endpoint URL as an audience;
- accept a missing `typ` or `client-authentication+jwt`, and reject `at+jwt` and `dpop+jwt`;
- enforce `jti` replay protection and a short `exp`;
- apply FAPI's timing window: accept `iat`/`nbf` up to 10 seconds in the future and reject anything more than 60 seconds ahead.

### DPoP comes down to twelve checks and a shared replay store

RFC 9449 §4.3 lists twelve checks ([RFC 9449](https://www.rfc-editor.org/rfc/rfc9449.html)):

- exactly one `DPoP` header holding a well-formed JWT;
- `typ` is `dpop+jwt`;
- an allow-listed asymmetric `alg`;
- a signature that verifies against a public-only `jwk`;
- `htm` and `htu` matching the request, with `htu` normalized and its query and fragment stripped;
- a valid nonce, when the server issued one;
- an acceptable `iat` window;
- when an access token is presented, an `ath` equal to its hash and a proof key matching the token binding.

For PAR, `dpop_jkt` can arrive in the body or as a header, and the server must reject the request if both are present and disagree.

node-oidc-provider, a certified FAPI 2.0 server, shows a workable implementation ([validate_dpop.js](https://github.com/panva/node-oidc-provider/blob/main/lib/helpers/validate_dpop.js)):

- **Nonces are stateless**, derived with HKDF over 60-second steps.
- **The replay cache** is keyed on `(clientId, jti)`.
- **`htu` is compared** against the server's own configured route URL.

In .NET, the equivalents are:

- a PostgreSQL `dpop_jti` table with a unique constraint and periodic cleanup, which removes any need for Redis;
- `HKDF` from the base class library for the nonces;
- a 60–120 second `iat` window instead of the library's 300 seconds;
- `htu` built from the configured issuer, never from `X-Forwarded-*` headers;
- signature verification before the replay cache is touched, so attackers cannot poison it.

### .NET 10 covers the cryptography without a framework

- **Signing.** `ECDsa` on P-256 gives ES256, and `RSA` with PSS padding gives PS256. EdDSA appears to be missing from the base class library: Fido2 pulls in NSec (libsodium) for Ed25519 ([NuGet: Fido2](https://packages.nuget.org/packages/Fido2)). Keep ES256 and PS256 only.
- **JWT validation.** `JsonWebTokenHandler` must pin `ValidTypes` and `ValidAlgorithms` and tighten `ClockSkew`. It must never resolve keys from `jku` or `x5u`: **CVE-2024-21643** was a Microsoft.IdentityModel package trusting `jku` by default ([GitHub Advisory GHSA-rv9j-c866-gp5h](https://github.com/advisories/GHSA-rv9j-c866-gp5h)).
- **Token typing.** Explicit `at+jwt` typing, not separate keys, is what prevents confusion between access tokens and ID tokens ([RFC 9068](https://www.rfc-editor.org/rfc/rfc9068.html)).
- **Key thumbprints.** `SecurityKey.ComputeJwkThumbprint` exists, but its documentation does not claim RFC 7638 compliance ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/microsoft.identitymodel.tokens.securitykey.computejwkthumbprint?view=msal-web-dotnet-latest)). Test it against the RFC's example.
- **Password hashing.** **`Rfc2898DeriveBytes` constructors are obsolete in .NET 10 (SYSLIB0060).** Use the one-shot `Rfc2898DeriveBytes.Pbkdf2` instead ([Microsoft Learn: SYSLIB0060](https://learn.microsoft.com/en-us/dotnet/fundamentals/syslib-diagnostics/syslib0060)).
- **Key storage.** Store signing keys in PostgreSQL, wrapped by a Data Protection key ring that is explicitly encrypted.
- **Passkeys.** **Fido2NetLib 4.3.3** (11 November 2026, MIT, targets net10.0) handles passkeys and brings native libsodium binaries with it.
- **TOTP.** Otp.NET 1.4.1 has no replay protection ([NuGet: Otp.NET](https://www.nuget.org/packages/Otp.NET)), and RFC 6238 forbids accepting the same OTP twice ([RFC 6238](https://www.rfc-editor.org/rfc/rfc6238.html)). Roughly 60 lines of your own code, tested against the RFC's 18 Appendix B vectors plus a last-used-step column, is the cleaner option.

The password section is out of date in two places:

- **Iteration count.** It specifies PBKDF2-HMAC-SHA512 at ≥210,000 iterations. **OWASP's cheat sheet, as fetched in December 2026, lists 220,000 for SHA-512 and 600,000 for SHA-256** ([OWASP Password Storage Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html)). Verify the figure and update it.
- **Minimum length.** The design cites NIST but allows 8-character member passwords and 12-character staff passwords where MFA is optional. **NIST SP 800-63B-4 requires at least 15 characters for single-factor passwords, and allows 8 only when the password is part of MFA.** It also recommends a keyed pepper and caps consecutive failures at 100 ([NIST SP 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html)). Either require MFA wherever passwords are shorter than 15 characters, raise the single-factor minimum, or drop the claim of NIST alignment. A 6-digit PIN should only ever be a second factor bound to a device.

### Conformance testing without Docker needs a public staging host

The hosted suite at certification.openid.net has these requirements ([OIDF FAPI OP testing](https://openid.net/certification/certification-fapi_op_testing/)):

- two registered clients with different keys;
- the suite's redirect URIs;
- JWKS entries that include `alg`;
- inbound access allowed from **35.196.44.185**;
- some tests need manual login and screenshot uploads.

The local suite is a docker-compose bundle of MongoDB 6, nginx and a Java 21 jar ([conformance-suite docker-compose-dev.yml](https://github.com/openid-certification/conformance-suite/blob/master/docker-compose-dev.yml)). Running it without Docker is undocumented and would take days to set up. The practical route is a public HTTPS UAT host for the IAM from the end of Phase 1A. Drive the hosted suite nightly with `run-test-plan.py` and an expected-failures file ([run-test-plan.py](https://github.com/openid-certification/conformance-suite/blob/master/scripts/run-test-plan.py)), using the plan `fapi2-security-profile-final-test-plan[client_auth_type=private_key_jwt][sender_constrain=dpop][openid=openid_connect][fapi_profile=plain_fapi]` ([run-tests.sh](https://github.com/openid-certification/conformance-suite/blob/master/.gitlab-ci/run-tests.sh)). Today's plan runs the suite only "before each release" and in Phase 10. Formal certification costs **US$700 (member) or US$3,500 (non-member) for OpenID Connect and US$1,000 or US$5,000 for FAPI 2**, per deployment, with OP and RP paid separately ([OIDF fee schedule](https://openid.net/certification/fees/)).

### Decide the mobile client route now

FAPI 2.0 admits only confidential clients, so ADR-019's Flutter app needs one of three routes:

- **A backend-for-frontend.** The simplest route, but it gives up sender-constraining at the device.
- **Per-install dynamic client registration.** Each install registers itself as a confidential client, the pattern Curity documents for mobile apps ([Curity](https://curity.io/resources/learn/authenticated-dcr-example/)).
- **Attestation-based client authentication.** Still a draft (-12, 13 October 2026) ([IETF draft](https://www.ietf.org/archive/id/draft-ietf-oauth-attestation-based-client-auth-12.html)), and experimental in node-oidc-provider ([README](https://github.com/panva/node-oidc-provider/blob/main/README.md)).

Per-install registration with a hardware-backed P-256 key and `private_key_jwt` fits the branch activation-code model, because the first login plus an activation code yields the initial access token. Put a dynamic-registration endpoint into the Release 2 IAM scope, and do not issue public clients any money-moving scope.

Message Signing (JAR, JARM and signed introspection) is an optional layer for non-repudiation ([FAPI 2.0 Message Signing](https://openid.net/specs/fapi-message-signing-2_0-final.html)). Defer it. Oversight of cooperatives moved from the National Bank of Ethiopia to federal and regional authorities ([Capital Ethiopia](https://capitalethiopia.com/2026/07/22/pitron-launches-digital-solution-to-prevent-paper-based-losses-in-ethiopian-financial-cooperatives/)), so any demand would come from partner banks, not from a regulator.

Structurally, borrow node-oidc-provider's discipline:

- one validator class per artifact (client assertion, DPoP proof, request object, access token);
- protocol state kept as single-use hashed rows, consumed with `UPDATE … WHERE consumed_at IS NULL` in the same transaction that issues tokens;
- a grant-family ID, so a replayed code revokes everything issued from it;
- the issuer taken from configuration, never from headers;
- one negative test for each MUST in the specifications.

## Core banking systems converge on business dates, pinned versions and pending holds

### Fineract: borrow the machinery, not the architecture

Apache Fineract today is a headless Java/Spring Boot monolith that routes every write through a command pipeline and runs as write, read and batch instances ([Fineract system.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/system.adoc)). It went PostgreSQL-only when FSIP-009 "passed unanimously" in April 2026, and **1.16.1, released 29 October 2026, is its current release** ([ASF board minutes](https://www.apache.org/foundation/board/minutes/Fineract.html); [ASF release catalog](https://release-catalog.apache.org/fineract/index.html)). The project's own records argue against adopting it:

- In April 2025 the board recorded concern that the code "cannot be used in production without significant work".
- In 2024, more than 70% of contributions came from one effort ([ASF board minutes](https://www.apache.org/foundation/board/minutes/Fineract.html)).
- FSIP-003 admits "the legacy loan module is far too complicated" to extend ([FSIP-003](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/fsip/fsip-003.adoc)).
- A June 2026 vendor pitch of Mifos for SACCOs never mentions shares, dividends, guarantors or check-off ([Intelligrow](https://intelligrow.co/blog/mifos-for-saccos-benefits-and-implementation-guide/)).
- No verified Ethiopian SACCO deployment was found.

Building your own core while borrowing Fineract's proven patterns is the right call.

Three Fineract areas carry over most directly.

**The business date and close-of-business (COB) framework.**
- Fineract keeps a per-tenant logical business date, with **COB date = business date − 1**, and validates every action against it, never the wall clock ([business-date.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/business-date.adoc)).
- COB runs as an ordered, per-tenant list of small business steps. Each loan is processed in its own transaction, so "only the failing loan is skipped".
- A `last_closed_business_date` on each account makes reruns no-ops and lets the system catch up one day at a time ([batch-jobs.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/batch-jobs.adoc)).
- During COB, a soft lock makes a real-time write run that account's COB first, and a hard lock returns 409 ([loan-locking.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/loan-locking.adoc)).
- Fineract also documents the framework's limits: standing instructions lose skipped dates, and **retained earnings are wrong if the business date jumps over a year end in one step** ([batch-jobs.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/batch-jobs.adoc)).

The design already has a per-tenant business date and `job_runs`. To absorb Fineract's lessons, add:

- a per-account `last_closed_business_date`;
- ordered per-tenant business steps;
- skip-and-record, which the existing `job_run_errors` table supports;
- catch-up one day at a time;
- standing instructions, check-off, dividends and year-end processing *inside* the end-of-day date loop, not as separate clock-driven jobs.

For Release 1, a tenant-level "EOD running" state that blocks postings is enough. Per-account locks with inline EOD become necessary only once 24×7 channels such as telebirr arrive.

**Accounting.** Fineract has products map semantic *roles* to GL accounts: FUND_SOURCE, LOAN_PORTFOLIO, INTEREST_RECEIVABLE and so on. Organization-level "financial activity" mappings cover CASH_AT_TELLER and PAYABLE_DIVIDENDS ([AccountingConstants.java](https://github.com/apache/fineract/blob/develop/fineract-core/src/main/java/org/apache/fineract/accounting/common/AccountingConstants.java)). The design's `gl_mappings` instead maps each (product, event) pair to one debit account and one credit account. That cannot express a repayment split across principal, interest, penalty and fees. Change it to two layers: posting templates refer to account roles, and each product maps roles to GL accounts. Do not copy Fineract's journal rows, which carry a mutable `reversed` flag ([JournalEntry.java](https://github.com/apache/fineract/blob/develop/fineract-accounting/src/main/java/org/apache/fineract/accounting/journalentry/domain/JournalEntry.java)).

**SACCO lending.**
- **Guarantors.** Fineract's model maps almost one-to-one onto SACCO practice: a mandatory guarantee as a percentage of principal, minimum shares from the borrower's own funds and from guarantors' funds ([LoanProductGuaranteeDetails.java](https://github.com/apache/fineract/blob/develop/fineract-loan/src/main/java/org/apache/fineract/portfolio/loanproduct/domain/LoanProductGuaranteeDetails.java)), holds placed at approval, release pro-rata as principal is repaid, and transfer from guarantor savings on default ([GuarantorDomainServiceImpl.java](https://github.com/apache/fineract/blob/develop/fineract-loan/src/main/java/org/apache/fineract/portfolio/loanaccount/guarantor/service/GuarantorDomainServiceImpl.java)). Fineract implements this as hidden event listeners. Ours should be explicit postings and holds from the single posting engine.
- **Payment allocation.** Fineract configures allocation as data: per product and per transaction type, twelve ordered rules with a required DEFAULT fallback ([advanced-payment-allocation.adoc](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/advanced-payment-allocation.adoc)). Copy this.
- **Maker-checker.** Fineract treats maker-checker as a flag on a permission, applied by a store of serialized commands ([CommandSource.java](https://github.com/apache/fineract/blob/develop/fineract-core/src/main/java/org/apache/fineract/commands/domain/CommandSource.java)). Its own FSIP-005 says the untyped JSON commands make up about 20% of the code base ([FSIP-005](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/fsip/fsip-005.adoc)). Store typed, versioned command payloads instead.
- **Module boundaries.** FSIP-012 reports that modules "import each other's internal classes directly" and proposes ArchUnit-enforced boundaries ([FSIP-012](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/fsip/fsip-012.adoc)). That is exactly what ArchUnitNET does for this design from day one.

| Copy | Avoid | Build (Fineract lacks it) |
|---|---|---|
| Per-tenant business date, COB = date − 1 | Database-per-tenant, N pools, N migrations | Compulsory/blocked savings as its own part |
| Ordered per-tenant EOD steps, `last_closed_business_date`, day-by-day catch-up | Running balances fixed up later by a batch job | Payroll check-off: employer, remittance file, reconciliation |
| Idempotency key claimed by unique insert before execution | Mutable `reversed` flags on journal rows | Iqub (ROSCA) with an auditable draw |
| Outbox with versioned event schemas | Two schedule engines and a dozen hard-coded allocation strategies | Murabaha, Mudarabah, Qard al-Hassan, Wadiah parts |
| Role-based product-to-GL mapping | Untyped JSON commands; derived summary columns that callers must refresh | Loan multipliers based on share capital; deposit rebates |
| Guarantor % rules, holds, pro-rata release | In-memory scheduler; EAGER aggregate loading | Amount-threshold maker-checker (already designed) |
| Delinquency buckets with history; pause/resume | Date-driven jobs outside the EOD loop | Encoded checks for the investment limits of Proclamation 1416/2026 |

### Commercial product engines validate parts and slots, with immutable versions

The three main commercial approaches sit at different points between code and configuration:

- **Thought Machine Vault** defines products as Python "smart contracts" over an engine that "does not consider, nor is it affected in any way by the products it runs" ([Thought Machine blog](https://www.thoughtmachine.net/blog/product-development)). An implementation partner reports that after a contract change "only new transactions use the new logic", with versions running side by side ([Vacuumlabs](https://vacuumlabs.com/vault-core-banking/)). A bank CTO writing about smart contracts, with the vendor unnamed, says that "every account is permanently pinned to the exact contract version it was originated under" ([FF News](https://ffnews.com/thought-leadership/we-built-this-bank-on-smart-contracts)).
- **Temenos Arrangement Architecture** composes vendor-coded "property classes", each with attributes and actions, into products. Product conditions set defaults and say which values are negotiable, and the product lifecycle runs Design → Proof → Publish ([t24dev wiki](https://github.com/mathisi-io/t24dev/wiki/aa)).
- **Mambu** validates `min ≤ default ≤ max` on each parameter. A whole-file YAML PUT deletes any product left out of the file ([Mambu docs](https://docs.mambu.com/md/docs/loan-products-configuration.txt)), so avoid copying that write model.

The parts-and-slots design matches Temenos's composition model, with Vault-style version pinning added.

Here the design documents disagree with each other. The architecture document stores a product version on an account "only where the contract fixes terms". The product-engine document keeps products on their approved part version "until a new product version is approved", so approving a new version can silently change how existing accounts behave. The fix has five parts:

- **Pin behaviour on every account.** Each account stores its `product_version_id` and part versions, which fixes its behaviour, plus a snapshot of the settings negotiated at opening.
- **Mark floating values explicitly.** A value meant to float, such as a savings rate table, is flagged as a reference that is resolved as of the posting date.
- **Make conversion deliberate.** Moving existing accounts to new behaviour is an audited bulk conversion that requires a simulator run and checker approval.
- **Keep old part code.** An old part implementation stays in the codebase as long as any account references it.
- **Adopt Temenos's controls.** Add the Design → Proof → Publish lifecycle and a negotiable min/default/max range per setting.

Keep the no-code condition language small and keep money-moving behaviour in code parts. Vault chose code over GUI configuration deliberately, and Thoughtworks praised it for developer effectiveness ([Thoughtworks Radar](https://thoughtworks.com/radar/platforms/thought-machine-vault)).

### Modern ledgers add pending holds, reason codes and posting templates

- **TigerBeetle** treats every transfer's `id` as its idempotency key. It resolves pending transfers by new post, void or expiry records, never by edits ([TigerBeetle: Data Modeling](https://docs.tigerbeetle.com/coding/data-modeling/)). Each transfer carries a `code` recording why it happened, plus indexed `user_data` fields for who, what and when.
- **Modern Treasury** lets a ledger transaction stay mutable only while `pending`, and exposes posted, pending and available balances ([Modern Treasury docs](https://docs.moderntreasury.com/platform/docs/transaction-status-and-balances)).
- **Formance** builds each transaction from single-source, single-destination postings ([Formance accounting model](https://docs-g8vbswewu-formance.vercel.app/ledger/reference/accounting-model)).

Together these suggest JSON posting templates evaluated by the one posting engine, not a full DSL. Every journal should record its event code, the product part that produced it, and both a value date and a posting date.

### Islamic and Ethiopian specifics change the chart of accounts

**Murabaha is a sale, not a zero-interest loan.** Under AAOIFI FAS 28, effective 1 January 2019, the institution first owns the asset. On sale it books a receivable at the selling price and a **deferred profit** balance, and it recognizes that profit using the effective profit rate on a time-proportionate basis. Late fees "must be donated to charity", and early-settlement discounts cannot be contractual ([Moosa 2023](https://www.mdpi.com/1911-8074/16/7/335/html)). Oracle FLEXCUBE gives each Islamic contract its own account type with named profit components ([Oracle FLEXCUBE](https://docs.oracle.com/cd/E88855_01/html/CI/CI05_Account_Types.htm)).

Ethiopian SACCOs already offer Mudarabah, Wadiah, Qard al-Hassan and Salam products, and their funding "must not come from interest-bearing sources" ([Addis Fortune](https://addisfortune.news/credit-cooperatives-gear-up-for-interest-free-services)). The National Bank of Ethiopia formalized Wakalah-based interest-free interbank lending in November 2026 ([Capital Ethiopia](https://capitalethiopia.com/2026/11/15/nbe-sets-25-million-birr-minimum-for-interest-free-interbank-market/)). The design's `murabaha_contracts` table has the right fields. It still needs:

- inventory, deferred-profit and charity-payable posting templates;
- a `fund_pool` ledger dimension, so interest-free products never draw on conventional liquidity;
- an early-settlement discount (*ibra*) modelled as an approval-gated activity, not a product rule.

**Cooperatives Proclamation No. 1416/2026 caps SACCO investments at 10% of total assets, and "members' savings cannot be used directly for investment"** ([Capital Ethiopia](https://capitalethiopia.com/2026/10/25/cooperatives-prepare-to-enter-investment-sector-under-new-proclamation/)). The ledger can check this rule directly. The competition is mostly bank- and telco-led:

- Awash Bank's 2023 "mini core" for cooperatives ([Addis Fortune](https://addisfortune.news/awash-bank-launches-mini-core-solution-for-cooperatives));
- Ethio Telecom's 2025 cloud core for MFIs and SACCOs ([TechAfrica News](https://techafricanews.com/2025/06/10/ethio-telecom-unveils-digital-core-banking-platform-for-mfis-and-cooperatives/));
- Pitron FinOS, built on Temenos, with four Ethiopian languages and Fayda integration ([Capital Ethiopia](https://capitalethiopia.com/2026/07/22/pitron-launches-digital-solution-to-prevent-paper-based-losses-in-ethiopian-financial-cooperatives/)).

Only about 20% of cooperatives had been audited as of January 2024 ([The Reporter](https://www.thereporterethiopia.com/38181/)). An immutable ledger and a read-only auditor role are therefore selling points, not just engineering hygiene.

## Twenty changes, ranked by when they bite

P0 items block Phase 0/1A code, P1 items belong in Phases 0–1, and P2 items can wait until the feature that needs them.

| # | Priority | Change | Where | Basis |
|---|---|---|---|---|
| 1 | P0 | Make refresh tokens for FAPI (BFF) clients non-rotating, client-authenticated and not DPoP-bound, with idle timeout tracked on the grant and absolute expiry kept. Keep rotation plus reuse detection only for a non-FAPI public-client profile. | FR-IAM-004; 04 §7; 15 §6–7, §15 | [FAPI 2.0 §5.3.2.1](https://openid.net/specs/fapi-security-profile-2_0-final.html), [RFC 9449 §5](https://www.rfc-editor.org/rfc/rfc9449.html) |
| 2 | P0 | Client assertions: `aud` must be the issuer string only; reject the token-endpoint URL; accept a missing `typ` or `client-authentication+jwt`; enforce `jti` replay protection and the 10 s/60 s timing rule; apply at PAR too. | FR-IAM-002; 15 §3 | [RFC 10070](https://www.rfc-editor.org/rfc/rfc10070.html) |
| 3 | P0 | Set the tenant with `set_config('app.tenant_id', @t, true)` in a transaction interceptor; run every unit of work in an explicit transaction; use a `NULLIF` policy function wrapped in `(SELECT …)`; add `ITenantConnectionFactory`; ban `TransactionScope`; add a `sacco_system` role for Hangfire and the outbox; create views with `security_invoker`; add catalog, behaviour and pool-reuse tests. | ADR-001; 04 §4.1; 05; 16 | [DEV](https://dev.to/wenceslaudev/postgres-rls-multi-tenancy-two-traps-that-silently-disable-your-policies-5gn8), [npgsql#4451](https://github.com/npgsql/npgsql/issues/4451), [PG RLS](https://www.postgresql.org/docs/current/ddl-rowsecurity.html) |
| 4 | P0 | One `MoneyRounding` owner with explicit `MidpointRounding` (`HalfUp` = `AwayFromZero`); ban parameterless `Math.Round`; the posting engine rejects scale > 2; no money `round()` in SQL; a rounding-residue GL account; confirm the rounding rule with auditors. | ADR-005; 02 RoundingMode; 03 §1 | [PG numeric](https://www.postgresql.org/docs/current/datatype-numeric.html), [Math.Round](https://learn.microsoft.com/en-us/dotnet/api/system.math.round?view=net-10.0) |
| 5 | P0 | Run the Hangfire server in a separate worker host (Windows Service or systemd) and have the API only enqueue; raise shutdown timeouts. | ADR-011; 04 §11; 16 | [IIS advanced config](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/iis/advanced) |
| 6 | P0 | Pin PostgreSQL 18 in every environment, run CI against 19 as well, and choose the production major in Phase 10. | ADR-002; 16 | [PG 19 release](https://postgresql.org/about/news/postgresql-19-released-3449), [Npgsql EF 10](https://www.npgsql.org/efcore/release-notes/10.0.html) |
| 7 | P1 | Use ArchUnitNET instead of NetArchTest; AwesomeAssertions or Shouldly instead of FluentAssertions; set the xUnit v3 MTP mode in `global.json`; put DB tests in their own project with parallelization off. | 04 §1, §3; 16 | [NetArchTest](https://www.nuget.org/packages/NetArchTest.Rules), [xUnit 4.0.0](https://xunit.net/releases/v3/4.0.0) |
| 8 | P1 | Put PDF generation behind `IStatementRenderer`; budget QuestPDF Professional (US$1,999); get the on-premise licensee answer in writing; record the decision as a new ADR. | 04 §1; 08 | [QuestPDF licence](https://www.questpdf.com/license/community.html) |
| 9 | P1 | Every account pins `product_version_id`, part versions and a snapshot of negotiated settings; floating references are flagged explicitly; conversions are audited and simulated; add Design → Proof → Publish and per-setting min/default/max. | 04 §6; 11 (part versions); 05 | [Vault partner](https://vacuumlabs.com/vault-core-banking/), [Temenos AA](https://github.com/mathisi-io/t24dev/wiki/aa) |
| 10 | P1 | Ledger: deterministic `FOR NO KEY UPDATE` lock order; `account_version` with `balance_after`; GL control balances derived at EOD, not inline; `UNIQUE (tenant_id, reversal_of_id)` and a unique source-event key; a period lock protocol; nightly clearing-account zero checks. | ADR-006; 04 §5; 05 §ledger | [PG locking](https://www.postgresql.org/docs/current/explicit-locking.html), [pgledger](https://github.com/pgr0ss/pgledger), [Stripe](https://stripe.dev/blog/ledger-stripe-system-for-tracking-and-validating-money-movement) |
| 11 | P1 | Replace `gl_mappings` (event → one debit and one credit account) with posting templates over account roles plus per-product role → GL maps. | 05 §ledger; 11 | [Fineract AccountingConstants](https://github.com/apache/fineract/blob/develop/fineract-core/src/main/java/org/apache/fineract/accounting/common/AccountingConstants.java) |
| 12 | P1 | Idempotency table gains status, command type, expiry and journal pointer; claim the key by unique insert before executing, in the same transaction; return 409 on a hash mismatch; retain keys for days. | 05; 13 | [Fineract idempotency](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/idempotency.adoc), [brandur](https://brandur.org/idempotency-keys) |
| 13 | P1 | EOD: per-account `last_closed_business_date`, ordered per-tenant steps, skip-and-record, day-by-day catch-up; standing instructions, check-off, dividends and year-end inside the date loop; a tenant-level EOD block in Release 1. | 04 §10; 03; 06 Phase 6 | [Fineract batch-jobs](https://github.com/apache/fineract/blob/develop/fineract-doc/src/docs/en/chapters/architecture/batch-jobs.adoc) |
| 14 | P1 | ASP.NET Core 10 settings: strict per-surface OpenAPI `ShouldInclude`; protect `/openapi`; `NumberHandling.Strict`; money converters tested against PipeReader input; `IExceptionHandler` logs itself; manual FluentValidation; replace `KnownNetworks`; encrypt the Data Protection key ring explicitly. | 13; 04 §7, §11 | [ASP.NET Core 10](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0), [Data Protection](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-encryption-at-rest) |
| 15 | P1 | Npgsql 10: use `DateOnly` in Dapper DTOs; set `Root Certificate` for VerifyFull; integration-test Hangfire.PostgreSql on Npgsql 10. | 04 §1; 16 | [Npgsql 10](https://www.npgsql.org/doc/release-notes/10.0.html) |
| 16 | P1 | IAM crypto and passwords: use one-shot `Pbkdf2` with the current OWASP iteration count; add a pepper; meet NIST lengths or drop the NIST claim; ES256/PS256 only; pin `typ`/`alg`; never use `jku`/`x5u`; write our own TOTP with replay protection. | 15 §5, §7, §10 | [SYSLIB0060](https://learn.microsoft.com/en-us/dotnet/fundamentals/syslib-diagnostics/syslib0060), [NIST 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html) |
| 17 | P1 | Stand up a public UAT IAM host from the end of Phase 1A and run the hosted FAPI 2.0 plan nightly with an expected-failures file; budget certification only if customers ask for it. | 15 §15; 06 Phases 1A, 10 | [OIDF testing](https://openid.net/certification/certification-fapi_op_testing/), [fees](https://openid.net/certification/fees/) |
| 18 | P2 | Flutter: per-install registration with a hardware-backed `private_key_jwt` key; track the attestation draft; no public client for money-moving scopes. | ADR-019; 15 §6 | [FAPI 2.0](https://openid.net/specs/fapi-security-profile-2_0-final.html), [attestation draft](https://www.ietf.org/archive/id/draft-ietf-oauth-attestation-based-client-auth-12.html) |
| 19 | P2 | Effective-dated versions: half-open `[)` ranges; keep `EXCLUDE` in raw SQL; rate change = shrink the old row, then insert the new one. | 04 §6 | [Npgsql temporal](https://www.npgsql.org/efcore/misc/temporal-constraints.html) |
| 20 | P2 | Islamic accounting templates (deferred profit, charity payable, `fund_pool` dimension); a Proclamation 1416/2026 investment-limit check; a tenant escape hatch to a dedicated database; a .NET 12 migration window and a CI licence audit. | 03; 05; 11; 08 | [Moosa 2023](https://www.mdpi.com/1911-8074/16/7/335/html), [Capital Ethiopia](https://capitalethiopia.com/2026/10/25/cooperatives-prepare-to-enter-investment-sector-under-new-proclamation/), [Crassula](https://crassula.io/guides/banking-multi-tenancy/) |

## Conclusion

None of the original technology choices failed. What broke is where two correct choices meet: FAPI 2.0 with a rotation habit borrowed from public-client guidance, RLS with connection pooling, a configurable rounding mode with PostgreSQL's fixed tie-breaking, and Hangfire with IIS's recycling model. Each of these seams fails silently: a missing row, a wrong cent or a skipped accrual, never an exception. For a one-person team, the defence is to give each seam a single owner in code (one interceptor, one rounding service, one posting engine, one worker host) and a test that fails loudly, such as the pool-reuse test, the midpoint-rounding vectors and the nightly conformance run.

The comparison with Fineract also changes where effort should go. Fineract's most valuable recent work is unglamorous: idempotency claims, close-of-business catch-up, account locks and journal aggregation. Its documented failures are of the same kind: stale summaries, lost scheduler fires and a year-end jump that corrupts retained earnings. These are exactly the parts a SACCO cannot buy from a vendor or patch after go-live. They deserve test investment in Phases 1 and 6 before any additional screens, and the in-house IAM deserves an external conformance gate from Phase 1A rather than Phase 10.
