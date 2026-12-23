# 04 — Architecture

**Status:** Draft v0.1 (2026-11-29)
**Decisions:** [08 Decisions](08-decisions.md) · **Data:** [05 Data Model](05-data-model.md) · **Products:** [11 Product Engine](11-product-engine.md) · **Portal:** [12 Member Portal](12-member-portal.md) · **API:** [13 API Design](13-api-design.md) · **Frontend:** [14 Frontend](https://github.com/henask12/Sacco-UI/blob/main/docs/14-frontend.md) · **IAM:** [15 IAM](15-iam.md)

---

## 1. Stack (decided)

| Layer | Choice |
|---|---|
| Backend | ASP.NET Core Web API, .NET 10 (LTS), C# |
| ORM | Entity Framework Core with Npgsql provider; Dapper for heavy read-only reports |
| Database | PostgreSQL 18, pinned in every environment (CI also runs against 19; production major chosen in Phase 10) |
| Multi-tenancy | Shared database, shared schema, `tenant_id` on every tenant-owned table, EF Core global query filters **plus** PostgreSQL row-level security |
| Money | `decimal` in C#, `numeric` in PostgreSQL |
| Background jobs | Hangfire (PostgreSQL storage) running in a separate worker host, `Sacco.Worker` (Windows Service or systemd); the API only enqueues jobs |
| IAM | **Our own IAM** (`Sacco.Iam`, ADR-021): OAuth 2.0 / OpenID Connect authorization server following RFC 9700 and the FAPI 2.0 Security Profile (PAR, PKCE, private_key_jwt, DPoP), passwords, TOTP, passkeys, RBAC with amount limits, SoD, sessions, audit — see [15 IAM](15-iam.md) |
| Validation | FluentValidation |
| Logging | Serilog (structured, to file and optionally Seq or a log server) |
| PDFs / Excel | QuestPDF / ClosedXML |
| API docs | OpenAPI (built-in .NET OpenAPI + Scalar or Swagger UI) |
| Tests | xUnit, Shouldly (or FluentAssertions with a commercial licence), Respawn; integration tests run against a locally installed PostgreSQL test database (no Testcontainers, since there is no Docker) |
| Frontend | Two Next.js (App Router) apps — **staff** back office and member **portal** — TypeScript, React |
| Monorepo | pnpm workspaces + Turborepo: `packages/ui` (shadcn components), `packages/lib`, `packages/api-client`, `packages/config` |
| UI | Tailwind CSS v4 + shadcn/ui; TanStack Table; shadcn Chart (Recharts); Sonner |
| Vite | Tooling only: Vitest, Storybook (Vite builder); shared packages contain no `next/*` imports so they also run in Vite |
| Data fetching | TanStack Query with TypeScript clients generated from the OpenAPI documents |
| Forms | React Hook Form + Zod with shadcn `Field`; product settings forms generated from JSON Schema |
| i18n | next-intl, English (`en`) and Amharic (`am`) |
| Money in UI | `decimal.js` or string amounts; never JS `number` for money |
| Future mobile | Member app on the Member API (no backend changes needed); technology decided later |
| Deployment | No Docker: IIS on Windows Server, or systemd + Nginx on Linux |

## 2. System context

```
 Staff browser ───► Staff app (Next.js, BFF) ──┐
                                               │ HTTPS     ┌────────────────────────────┐
 Member browser ──► Portal (Next.js, BFF) ─────┼──────────►│ ASP.NET Core API           │
                                               │           │  • Staff API   /api/v1      │
 Member mobile app (later) ────────────────────┤           │  • Member API  /api/v1/me   │
 Field-officer app (later) ────────────────────┘           │  • Platform API             │
                                                           │  • Own IAM (OAuth / OIDC)   │
 Employers, payment providers (later) ──── Integration API │  • Hangfire jobs, outbox    │
 SMS gateway / push (later) ◄────────────── outbox ────────└─────────────┬──────────────┘
                                                                         │
                                                              ┌──────────▼─────────┐
                                                              │ PostgreSQL         │
                                                              │ (one database)     │
                                                              └────────────────────┘
```

- **API-first:** all business logic, validation and authorization live in the .NET API. Web apps and future mobile apps are clients of the same endpoints ([13 API Design](13-api-design.md)).
- **Next.js apps as thin BFFs (backend for frontend):** they run the OIDC login redirect, keep tokens in secure httpOnly cookies and forward API calls. They contain no business logic, so a mobile app gets exactly the same behaviour.
- **Two .NET processes** in Release 1: the API (HTTP endpoints and our IAM on its own host name) and `Sacco.Worker` (Hangfire server, outbox relay, end-of-day). Same code base, different hosts, so IIS idle timeouts and app-pool recycling can never stop or interrupt a job (ADR-011, amended).

## 3. Backend structure: modular monolith with clean layers

```
Sacco.sln
├─ src/
│  ├─ Sacco.Api/                 HTTP endpoints per surface (Staff, Member, Platform), middleware, tenant resolution, OpenAPI
│  ├─ Sacco.Iam/                 Our own IAM: OAuth 2.0 / OIDC authorization server, authentication, sessions, access control, keys, audit, login pages (hosted in the API process on id.<domain>)
│  ├─ Sacco.Iam.Validation/      Token and DPoP validation used by the API
│  ├─ Sacco.Application/         Use cases (commands/queries), DTOs, validators, interfaces
│  │   ├─ Tenancy/  MasterData/  ProductEngine/  Members/  Groups/  Shares/  Savings/  Loans/
│  │   ├─ Guarantees/  Transactions/  Payroll/  Accounting/  Reporting/
│  │   ├─ MemberPortal/ (Member API use cases: me/…)
│  │   └─ Notifications/  Audit/  Identity/
│  ├─ Sacco.Domain/              Entities, value objects, domain services, business rules
│  │   └─ (same module folders; no dependency on EF, ASP.NET or any infrastructure)
│  ├─ Sacco.Infrastructure/      EF Core DbContext, configurations, migrations, RLS setup,
│  │                             Hangfire jobs, SMS, file storage, PDF/Excel, calendar
│  └─ Sacco.Worker/              Worker host: Hangfire server, outbox relay, end-of-day (Windows Service / systemd)
├─ tests/
│  ├─ Sacco.Domain.Tests/        Pure unit tests for calculations and rules
│  ├─ Sacco.Application.Tests/   Use-case tests with test database
│  ├─ Sacco.Api.Tests/           Endpoint tests incl. tenant isolation suite
│  └─ Sacco.Architecture.Tests/  Layer dependency rules (NetArchTest or ArchUnitNET)
(Next.js apps: separate repository Sacco-UI)
```

**Dependency rule:** `Api → Application → Domain`; `Infrastructure → Application, Domain`. Domain references nothing else. Architecture tests enforce this.

**Module boundaries:** a module talks to another module only through its Application interfaces (for example `ISavingsPledgeService` used by Loans), never by touching the other module's tables directly.

### 3.1 Request pipeline

```
HTTPS → Exception handler (ProblemDetails) → Correlation ID → Authentication (JWT)
      → Tenant resolution (from claim) → Authorization (permission policy)
      → Endpoint → Validator → Use case → Domain → Unit of work (single DB transaction)
      → Posting engine → Audit interceptor → Commit
```

### 3.2 Domain-critical services

| Service | Responsibility |
|---|---|
| `IMasterDataResolver` | Returns the product, rate, fee and rule version effective on a given date |
| `IPostingEngine` | Turns a business event into a balanced journal using GL mapping; only way to post money |
| `IInterestCalculator` | Savings accrual and loan interest, all methods |
| `IScheduleGenerator` | Loan repayment schedules |
| `IEligibilityService` | Loan eligibility checks and max-loan calculator |
| `IGuaranteeService` | Capacity, pledge, release, recovery |
| `IApprovalService` | Maker-checker and approval matrix routing |
| `ICalendarService` | Ethiopian ↔ Gregorian conversion, schedule dates, holidays, business date |
| `INumberSequenceService` | Gap-tolerant per-tenant sequences |
| `IPartRegistry`, `IProductComposer` | Product parts catalog and composition of a product version into runnable behaviour ([11 §8](11-product-engine.md#8-technical-design)) |
| `IProductSimulator` | Runs product scenarios without posting |
| `IConditionEvaluator` | Evaluates no-code conditions |
| `ICurrentMember` | Member identity from the token for the Member API; never from input |
| `IOutbox` | Domain events for SMS, push and webhooks |

## 4. Multi-tenancy design

**Model:** shared database, shared schema, `tenant_id uuid not null` on every tenant-owned table ([ADR-001](08-decisions.md)).

### 4.1 Layers of protection

1. **Tenant context:** middleware reads `tenant_id` from the authenticated user's JWT claim and sets a scoped `ITenantContext`. A request without a tenant cannot reach tenant endpoints. Tenant is **never** taken from the request body or query string.
2. **EF Core global query filter:** every entity implementing `ITenantOwned` gets `HasQueryFilter(e => e.TenantId == _tenant.Id)`. A `SaveChanges` interceptor stamps `TenantId` on insert and throws if an entity's `TenantId` differs from the context.
3. **PostgreSQL row-level security (defense in depth):**
   - Each tenant table: `ALTER TABLE … ENABLE ROW LEVEL SECURITY; ALTER TABLE … FORCE ROW LEVEL SECURITY;`
   - Policy: `USING (tenant_id = (SELECT sacco.current_tenant_id())) WITH CHECK (tenant_id = (SELECT sacco.current_tenant_id()))`. `sacco.current_tenant_id()` returns `NULLIF(current_setting('app.tenant_id', true), '')::uuid`, so a missing tenant matches no rows instead of failing with a cast error, and the `(SELECT …)` wrapper evaluates it once per query instead of once per row.
   - **The tenant is set per transaction, never per connection** (amended 2026-12-22): a `DbTransactionInterceptor` (sync and async) runs `SELECT set_config('app.tenant_id', @id, true)` straight after every `BEGIN`, so the value disappears at commit or rollback and cannot leak to the next user of a pooled connection. Every unit of work, reads included, runs in an explicit transaction. `TransactionScope` is banned (Npgsql may skip its connection reset there). Dapper code uses `ITenantConnectionFactory`, which opens the transaction and sets the tenant the same way. Views are created `WITH (security_invoker = true)`.
   - The application connects as a **non-owner role** (`sacco_app`) so RLS applies. Migrations run as a separate owner role (`sacco_owner`). A third role, `sacco_system` (BYPASSRLS), is used only by `Sacco.Worker` for cross-tenant infrastructure work (outbox relay, tenant dispatcher); tenant jobs themselves run as `sacco_app` with the tenant set per transaction.
4. **Tests:** an isolation test suite creates two tenants and calls every endpoint and job as tenant A, asserting nothing from tenant B is ever returned or changed. It also includes a **pool-reuse test** (tenant A's transaction then tenant B's on the same pooled connection) and a **catalogue test** that every table with `tenant_id` has RLS enabled and forced.

### 4.2 Keys and indexes

- Primary keys: `uuid` (UUID v7, time-ordered, generated in .NET with `Guid.CreateVersion7()`).
- Every unique business key includes the tenant: `UNIQUE (tenant_id, member_no)`, `UNIQUE (tenant_id, code)`.
- Every foreign key to a tenant-owned table also carries `tenant_id` (composite FK `(tenant_id, id)`) so a row can never reference another tenant's row.
- Most indexes start with `tenant_id`.

### 4.3 Platform-level data

Tables without `tenant_id`: `tenants`, platform users, platform settings, national reference data (regions), master templates, Hangfire tables. Platform admins use a separate API area (`/platform/...`) with its own policies. Support access to a tenant requires a tenant-granted, time-limited, audited grant.

### 4.4 Jobs and tenancy

Recurring jobs are enqueued **per tenant** (`InterestAccrualJob(tenantId, businessDate)`). The job sets the tenant context, and every transaction it opens sets `app.tenant_id` exactly as a web request does. A dispatcher job loops over active tenants and enqueues their jobs.

## 5. Money and ledger

- **Posting engine is the only writer of money.** Use cases never update balances directly.
- Tables: `journal_entries` (header) and `journal_lines` (account, debit, credit, member account / loan reference). Check constraint: `debit >= 0 AND credit >= 0 AND (debit = 0 OR credit = 0)`; a deferred constraint trigger checks Σ debit = Σ credit per entry.
- **Append-only:** no `UPDATE` or `DELETE` on journal tables (enforced by DB permissions and triggers). Corrections are reversal entries.
- **Balances:** member account and loan balances are kept in balance tables updated in the same transaction as the journal (for speed), and a daily reconciliation job checks them against the journal.
- **Concurrency:** posting to an account takes a row lock (`SELECT … FOR UPDATE`) on its balance row; optimistic concurrency (`xmin` row version) on other aggregates.
- **Idempotency:** every money-moving command carries an `IdempotencyKey`, stored with a unique index `(tenant_id, idempotency_key)`.

## 6. Master data versioning

- Header table (`saving_products`) holds the stable identity and code.
- Version table (`saving_product_versions`) holds all parameters with `effective_from`, `effective_to`, `status`, `version_no`, `approved_by`, `approved_at`.
- Exclusion constraint prevents overlapping active versions: `EXCLUDE USING gist (tenant_id WITH =, product_id WITH =, daterange(effective_from, effective_to, '[]') WITH &&) WHERE (status = 'Active')` (requires the `btree_gist` extension).
- Complex, rarely-queried parameter groups may be stored as validated `jsonb` within a version, but anything used in queries or calculations goes in typed columns.
- **Every account and loan pins the product version it was opened on** (`product_version_id`), the part versions, and a snapshot of its negotiated settings (amended 2026-12-22). A parameter that should follow later versions (for example a tenant-wide savings rate change) is marked *floating* explicitly; everything else stays as opened. Moving existing accounts to a new version is an explicit, audited, simulated conversion with maker-checker, never a side effect of publishing.
- Product versions move through **Draft → Proof (simulated and reviewed) → Published**; a published version is immutable. Each setting can declare min / default / max for what may be negotiated per account.

## 7. Security

- Passwords and MFA: handled by our IAM — PBKDF2-HMAC-SHA512 hashing, breached-password list, throttling and lockout, TOTP, passkeys, recovery codes; MFA mandatory for staff with money, approval or IAM permissions. SMS OTP later (ADR-018).
- Tokens: our IAM ([15 IAM](15-iam.md)) issues DPoP-bound JWT access tokens (10 min) and refresh tokens that, for our FAPI (confidential) clients, are not rotated but bound to the client's authentication (FAPI 2.0); the API validates the token and the DPoP proof on every request. Web: Next.js holds tokens server-side in httpOnly, Secure, SameSite cookies. Mobile (later): Authorization Code + PKCE, tokens in device secure storage.
- Separate scopes and audiences per surface (`staff_api`, `member_api`, `platform_api`); a member token can never call staff endpoints.
- Member isolation: Member API use cases read `member_id` from the token; automated tests prove member A cannot read member B's data.
- Permissions: named permissions (`loans.approve`, `masterdata.edit`, …) mapped to roles per tenant; policy-based authorization on every endpoint; amount limits checked in use cases.
- Branch restriction as a second query filter for branch-scoped users.
- Audit: EF Core `SaveChanges` interceptor writes `audit_log` rows (entity, id, action, before/after JSON, user, IP, correlation ID). Audit table is insert-only.
- Secrets: environment variables or Windows DPAPI / `dotnet user-secrets` in development; never in the repository.
- HTTPS everywhere; HSTS; CORS restricted to the Next.js origin; rate limiting on auth endpoints.

## 8. API conventions

Full rules, including mobile readiness, are in [13 API Design](13-api-design.md). Summary:

- Surfaces: Staff `/api/v1/...`, Member `/api/v1/me/...`, Platform `/api/v1/platform/...`, each with its own OpenAPI document.
- REST, JSON, versioned base path `/api/v1`; additive changes only within v1, checked in CI.
- Resource style: `/api/v1/members/{id}/savings-accounts`, `/api/v1/loan-applications/{id}/approve` for actions.
- Errors: RFC 9457 ProblemDetails with an error code (`LOAN_ELIGIBILITY_FAILED`) and field errors.
- Money in JSON as **strings** (`"amount": "1250.00"`) to avoid JS float issues; rates as strings (`"0.130000"`).
- Dates as ISO `YYYY-MM-DD` (Gregorian); the UI converts to Ethiopian for display.
- Pagination: cursor-based for feeds (transactions, notifications); `page`/`pageSize` (max 200) with total count for staff tables.
- Caching and concurrency: `ETag` / `If-None-Match` on GETs, `If-Match` on updates.
- Idempotency: `Idempotency-Key` header on money-moving POSTs.
- OpenAPI document is the contract; the frontend client is generated from it in CI.

## 9. Frontend structure

Full design in [14 Frontend](https://github.com/henask12/Sacco-UI/blob/main/docs/14-frontend.md).

```
Sacco-UI/   (separate repository)
├─ apps/staff/        Next.js back office (module pages + BFF route handlers)
├─ apps/portal/       Next.js member portal (mobile-first, PWA, Member API only)
├─ packages/ui/       shadcn/ui components + SACCO composites (MoneyInput, EthDatePicker, SchemaForm, …)
├─ packages/lib/      money, Ethiopian calendar, formatters (pure TypeScript, Vitest)
├─ packages/api-client/  generated from OpenAPI (staff, member, platform) — do not edit
└─ packages/config/   tsconfig, eslint, Tailwind preset
```

- Server components for read pages; client components for forms and interactive tables.
- Permissions hide actions the user cannot perform; the API still enforces them.
- Product settings screens are generated from part JSON Schemas, so new parts need no UI code.
- Amharic font: Noto Sans Ethiopic (self-hosted).

## 10. Background jobs

| Job | Schedule (tenant business date) |
|---|---|
| End-of-day dispatcher | Triggered by tenant EOD action or a nightly time |
| Savings interest accrual | Daily |
| Savings interest posting | Per product frequency |
| Contribution arrears + penalties | Daily after due date + grace |
| Loan penalty calculation | Daily |
| Delinquency / aging update | Daily |
| Guarantor notifications | Daily |
| Dormancy check, hold expiry | Daily |
| Standing instructions, maturities | Daily |
| Subledger ↔ GL reconciliation | Daily |
| Provisioning | Month-end |
| Period close | Month-end (manual trigger) |
| Year-end close, dividends | Manual trigger after GA approval |
| SMS dispatch | Continuous queue |

Each job records a `job_runs` row `(tenant_id, job_name, business_date)` with a unique index, so the same run cannot post twice. Jobs process in batches with checkpoints so they can resume.

## 11. Deployment without Docker

### Option A — Windows Server

- API: published (`dotnet publish -c Release`) to IIS with the ASP.NET Core Hosting Bundle; app pool set to "No Managed Code".
- Worker: `Sacco.Worker` published as a Windows Service (`UseWindowsService()`), with a shutdown timeout long enough for a running batch to reach its checkpoint.
- Next.js (staff and portal apps): `output: 'standalone'` builds, each run with Node.js as a Windows service (NSSM, WinSW or PM2 with pm2-installer); IIS reverse proxy (URL Rewrite + ARR) in front, one host name per app.
- PostgreSQL: native Windows install on a separate server or managed service.

### Option B — Linux (Ubuntu)

- API and worker: the Kestrel API and `Sacco.Worker` as two `systemd` services (`UseSystemd()`, `KillSignal=SIGTERM`, `TimeoutStopSec` long enough for a batch checkpoint).
- Next.js (staff and portal apps): standalone builds, each as a `systemd` service (or PM2).
- Nginx: TLS termination (Let's Encrypt or a purchased certificate), reverse proxy to the API and both apps.
- PostgreSQL: native packages.

### Common

- Hosting: an Ethiopian hosting company (ADR-017); data and backups stay in Ethiopia. Both Windows Server and Linux are supported, with a deployment script for each.
- Portal subdomains: `{sacco}.<portal-domain>` needs wildcard DNS and a wildcard TLS certificate (purchased, or Let's Encrypt with DNS validation — check the provider supports it).
- Environments: Development (local), Test/UAT, Production. Each with its own database.
- CI (GitHub Actions or Azure DevOps): build, test (against a PostgreSQL service on the runner — a native install, not a container), publish artifacts, generate the API client.
- Deployment script: copy artifacts, run migrations (EF Core migration bundle `efbundle` run as the owner role), restart services, health check.
- Backups: nightly `pg_dump` plus WAL archiving for point-in-time recovery; backups copied off-server; restore tested quarterly.
- Monitoring: health endpoints (`/health/live`, `/health/ready`), Hangfire dashboard (admin only), log alerts.

## 12. Integrations (later)

| Integration | Approach |
|---|---|
| SMS gateway (later — no SMS in Release 1) | `ISmsSender` interface only in Release 1; provider chosen later (local aggregators, Ethio Telecom, Safaricom Ethiopia) |
| Telebirr / CBE Birr / M-Pesa Ethiopia | Inbound payment callbacks → suspense → matched posting; outbound disbursements with approval |
| Banks | Statement import for reconciliation; transfers via bank APIs where available |
| Fayda ID | Verification at KYC through the national ID program's authorized integration |
| Employer payroll | File-based (Excel/CSV) first; API later |
