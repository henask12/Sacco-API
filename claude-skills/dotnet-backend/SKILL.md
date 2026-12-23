---
name: dotnet-backend
description: Conventions for the ASP.NET Core (.NET 10) backend of this project — solution layout, layers, endpoints, use cases, validation, EF Core with PostgreSQL, migrations, errors, auth, logging and tests, without Docker. Use for any C#, API, EF Core or backend test work.
---

# .NET backend conventions

Architecture reference: `docs/04-architecture.md`. Tenancy: `multi-tenancy` skill. Money: `money-and-ledger` skill.

## Layout and dependencies

```
src/Sacco.Api            endpoints per surface (Staff, Member, Platform), middleware, DI composition, OpenAPI documents
src/Sacco.Iam            our own IAM (see the `iam` skill)
src/Sacco.Iam.Validation token + DPoP validation used by the API
src/Sacco.Application    commands/queries + handlers, DTOs, validators, interfaces (ports)
src/Sacco.Domain         entities, value objects, domain services, enums, domain errors
src/Sacco.Infrastructure EF Core, configurations, migrations, interceptors, Hangfire, PDF/Excel, SMS
src/Sacco.Worker         worker host: Hangfire server, outbox relay, end-of-day (Windows Service / systemd)
tests/*                  Domain, Application, Api (incl. isolation), Architecture
```

`Api → Application → Domain`; `Infrastructure → Application, Domain`. Domain must not reference EF Core, ASP.NET Core, Hangfire or any I/O. Architecture tests enforce this — keep them green.

Organise by module folder inside each project (`Savings/`, `Loans/`, …), and by feature inside modules (`Savings/Withdraw/WithdrawCommand.cs`, `…Handler.cs`, `…Validator.cs`).

## Coding standards

- Nullable reference types on, warnings as errors, analyzers on, file-scoped namespaces, `sealed` by default for classes not meant for inheritance.
- Central package versions in `Directory.Packages.props`; SDK pinned in `global.json`.
- Async all the way with `CancellationToken` passed through.
- `DateOnly` for business dates, `DateTimeOffset` (UTC) for timestamps; inject `IClock` and `IBusinessDateProvider` — never `DateTime.Now`.
- IDs: `Guid.CreateVersion7()`; consider strongly typed IDs for core aggregates.
- Domain entities protect invariants: private setters, factory methods, state-transition methods that throw `DomainException` with an error code.
- No business logic in endpoints or EF configurations.

## Endpoints

- Minimal APIs grouped per module (`app.MapGroup("/api/v1/savings")`) or controllers — pick one style per module and stay consistent.
- Every endpoint: `.RequireAuthorization("permission:savings.withdraw")`, request DTO → command, returns DTO, documented response types.
- Errors as RFC 9457 ProblemDetails with `code` (e.g. `SAV_INSUFFICIENT_AVAILABLE_BALANCE`) and `errors` for field validation. Map `DomainException` → 422, validation → 400, not found → 404, concurrency → 409.
- Money-moving POSTs require the `Idempotency-Key` header.
- Pagination `page`/`pageSize` (max 200) with `totalCount`.

## EF Core and PostgreSQL

- One `SaccoDbContext` for tenant data (with filters) and a separate `PlatformDbContext` for platform tables.
- `IEntityTypeConfiguration<T>` per entity; snake_case naming (`EFCore.NamingConventions`); explicit precision on every decimal; enums as strings.
- Optimistic concurrency using PostgreSQL `xmin` (`.IsRowVersion()` with Npgsql) on mutable aggregates.
- Read queries: `AsNoTracking()`, project to DTOs with `Select`. Heavy reports: Dapper with tenant filter.
- Migrations: one per change, reviewed SQL (`dotnet ef migrations script`), never edit an applied migration. Include RLS/grants via the migration helper. Deploy with an EF migration bundle run as `sacco_owner`.
- Unit of work = one DB transaction per command; the posting engine joins the same transaction. Reads run in a transaction too (the tenant is set per transaction — see the `multi-tenancy` skill). No `TransactionScope`.
- Money precision: configure `HavePrecision(18, 2)` globally for `decimal` in `ConfigureConventions`; serialize money as JSON strings (`JsonNumberHandling.WriteAsString` / custom converter).

## Auth

- Authentication and tokens come from **our own IAM** (`Sacco.Iam`, `docs/15-iam.md`). Load the `iam` skill for any change there. No OpenIddict, Duende, Keycloak or ASP.NET Core Identity.
- The API is a resource server: `Sacco.Iam.Validation` checks the JWT access token (signature via JWKS, `iss`, `aud` = the surface, expiry) **and** the DPoP proof on every request, plus the emergency denylist.
- Scopes/audiences per surface: `staff_api`, `member_api`, `platform_api`. Endpoint groups require their audience and scope.
- Claims: `sub`, `tenant_id`, `actor_type`, `member_id` (members), `branch_id` (staff), `acr`, `auth_time`, `sid`. Permissions are resolved server-side per request (cached with a version key), never read from the token.
- Sensitive actions check step-up (`acr = mfa`, recent `auth_time`) and return the RFC 9470 challenge when needed.
- Amount limits per role checked in handlers via `IApprovalService`, not only in policies.
- Member API handlers get the member from `ICurrentMember`, never from input.

## Logging and audit

- Serilog structured logs with `TenantId`, `UserId`, `CorrelationId`; no PII or secrets in logs.
- Audit via `SaveChanges` interceptor writing before/after JSON to `audit_log`.

## Testing (no Docker)

- Domain tests: pure, fast, no database.
- Application/API tests: run against the local PostgreSQL `sacco_test` database. Use `WebApplicationFactory`, apply migrations once per test run, reset data with Respawn between tests (reset as owner, run app code as `sacco_app` so RLS is exercised).
- Naming: `Method_Scenario_ExpectedResult`. Use test data builders.
- Every new endpoint: happy path, validation failure, permission denied, tenant isolation; Member API endpoints also member isolation and cross-surface token rejection (see the `api-design` skill).
- CI installs PostgreSQL natively on the runner (e.g. `apt-get install postgresql` or the Windows installer) — no service containers.

## Before you finish

`dotnet build -warnaserror` and `dotnet test` green; migration script reviewed; OpenAPI updated, breaking-change check green and the contract copied to Sacco-UI and its clients regenerated (`pnpm generate:api` there); docs updated if behaviour changed.
