# 08 — Architecture Decision Record (ADR) Log

Each decision: context, decision, consequences. Status is **Accepted** (decided by the project owner), **Proposed** (recommended, awaiting confirmation) or **Superseded**.

To add a decision, copy the template at the end and give it the next number.

---

## ADR-001 — Multi-tenancy: shared database, `tenant_id` column, plus row-level security
**Status:** Accepted (2026-11-29)

**Context.** The platform serves many SACCOs. Options were database per tenant, schema per tenant, or a shared schema with a tenant column.
**Decision.** One PostgreSQL database and schema. Every tenant-owned table has `tenant_id`. Isolation is enforced by EF Core global query filters and, as a second layer, PostgreSQL row-level security with `app.tenant_id` set **per transaction** (`set_config(..., true)` from a transaction interceptor). The app connects as a non-owner role. *Amended 2026-12-22: per-connection settings can leak through connection pooling.*
**Consequences.** Simplest to run and migrate without Docker; one migration applies to all tenants. Requires discipline: composite keys and FKs include `tenant_id`, and an isolation test suite must cover every endpoint and job. Very large tenants could later move to their own database using the same schema.

## ADR-002 — Database: PostgreSQL
**Status:** Accepted (2026-11-29)

**Context.** Need exact decimal arithmetic, strong transactions, row-level security and no licence cost.
**Decision.** PostgreSQL with the Npgsql EF Core provider. *Amended 2026-12-22:* PostgreSQL 18 is pinned in every environment; CI also runs against PostgreSQL 19 (released November 2026); the production major is chosen in Phase 10.
**Consequences.** RLS, exclusion constraints (`btree_gist`) and `jsonb` are available. All environments use the same major version.

## ADR-003 — Backend .NET API, frontend Next.js
**Status:** Accepted (2026-11-29)

**Decision.** ASP.NET Core Web API on .NET 10 LTS as the only home of business logic and authorization; Next.js (App Router, TypeScript) for the web apps as thin BFFs. UI built with Tailwind CSS v4 and shadcn/ui (see ADR-015).
**Consequences.** The OpenAPI contracts are the boundary; TypeScript clients are generated. Next.js never talks to the database.

## ADR-004 — No Docker
**Status:** Accepted (2026-11-29)

**Decision.** No containers in development, CI or production. Services run natively (IIS on Windows Server, or systemd + Nginx on Linux); PostgreSQL installed natively.
**Consequences.** Setup scripts and pinned tool versions (`global.json`, `.nvmrc`) replace container images. Integration tests use a locally installed PostgreSQL test database (no Testcontainers). CI runners install PostgreSQL directly.

## ADR-005 — Money as `decimal` / `numeric`
**Status:** Accepted (2026-11-29)

**Decision.** `decimal` in C#; `numeric(18,2)` for amounts, `numeric(18,6)` for accruals, `numeric(9,6)` for rates in PostgreSQL; money as strings in JSON; `decimal.js` or strings in the frontend. No `float`/`double`/JS `number` for money or rates anywhere.
**Consequences.** Need a decimal power helper (no `Math.Pow` for decimal). Rounding only at defined points with the tenant's rounding mode. *Amended 2026-12-22:* PostgreSQL rounds numeric ties away from zero while C# `Math.Round(decimal)` defaults to banker's rounding, so one `MoneyRounding` service owns all money rounding with an explicit `MidpointRounding`; parameterless `Math.Round` is banned by an analyzer; the posting engine rejects amounts with more than 2 decimals; SQL never rounds money; a rounding-residue GL account absorbs residues.

## ADR-006 — Append-only double-entry ledger with a single posting engine
**Status:** Proposed

**Decision.** All money movements go through `IPostingEngine`, which writes balanced journals. Journals are never updated or deleted; corrections are reversals. Balance tables are updated in the same transaction and reconciled daily.
**Consequences.** Full audit trail and reliable financial statements; slightly more work for corrections.

## ADR-007 — Effective-dated, maker-checker master data
**Status:** Proposed

**Decision.** Products, rates, fees and rules are versioned with `effective_from`/`effective_to`, non-overlapping (exclusion constraint), and activated only after approval by a different user.
**Consequences.** Calculations are reproducible for any past date; a little more complexity in queries (always resolve by date).

## ADR-008 — Store Gregorian dates, display Ethiopian
**Status:** Proposed

**Decision.** Persist `date` / `timestamptz` (UTC) only. Ethiopian dates are a presentation and input format, converted in the API (for reports and PDFs) and in the UI. Loan and contribution schedules can be *computed* in the Ethiopian calendar via `ScheduleCalendar`.
**Consequences.** Standard date arithmetic and indexing; conversion library must be thoroughly tested.

## ADR-009 — Auth: tokens issued by the .NET API, held by Next.js in httpOnly cookies
**Status:** Superseded by ADR-012

**Decision.** The API issues short-lived JWTs and rotating refresh tokens. Next.js route handlers perform login, store tokens in httpOnly Secure cookies and proxy API calls. Tenant comes only from the token claim.
**Consequences.** Tokens are not exposed to browser JavaScript; one auth implementation.

## ADR-010 — Modular monolith with clean layers
**Status:** Proposed

**Decision.** One deployable API with modules (Members, Savings, Loans, …) and layers (Api → Application → Domain; Infrastructure implements interfaces). Architecture tests enforce boundaries.
**Consequences.** Simple deployment; can extract modules later if needed.

## ADR-011 — Hangfire for background jobs, per-tenant and idempotent
**Status:** Proposed

**Decision.** Hangfire with PostgreSQL storage. Jobs are enqueued per tenant and guarded by a unique `job_runs (tenant_id, job_name, business_date)` row. *Amended 2026-12-22:* the Hangfire server runs in a separate worker host (`Sacco.Worker`, Windows Service or systemd); the API only enqueues.
**Consequences.** Dashboard and retries out of the box; two processes to deploy and monitor; jobs are unaffected by IIS idle timeouts and recycling.

## ADR-012 — OAuth 2.0 / OpenID Connect with OpenIddict, for web now and mobile later
**Status:** Superseded by ADR-021 (2026-12-22)

**Context.** Web apps need secure sessions now; a member mobile app (and later a field-officer app) must sign in without new backend work.
**Decision.** OpenIddict on ASP.NET Core Identity in the API process. Web apps use Authorization Code + PKCE as confidential BFF clients (tokens in httpOnly cookies). Mobile apps will use Authorization Code + PKCE as public clients via the system browser. Rotating refresh tokens with reuse detection; scopes per API surface; login and OTP pages served once by the identity module.
**Consequences.** One standard login for all clients; no custom token protocol. Small learning curve for OpenIddict. Alternative if needed: custom token endpoints (simpler, less standard). Without SMS in Release 1 (ADR-018), member first login uses a branch-issued activation code; second factor is an authenticator app (TOTP).

## ADR-013 — Product engine: products composed of parts, templates as data
**Status:** Accepted (2026-11-29)

**Context.** New saving and loan products — and new kinds of product — must be possible without code changes.
**Decision.** Fixed slots per product kind; each slot takes a part (behaviour in code with a typed settings schema, compatibility rules and GL events). Templates, products, conditions and custom fields are data. Settings forms are generated from part schemas. Domain code never branches on product codes.
**Consequences.** Anything expressible by the parts catalog is configuration only. A genuinely new behaviour needs one new part (code), after which it is configuration for every tenant. Requires disciplined part design and a simulator.

## ADR-014 — API-first and mobile-ready, with separate surfaces
**Status:** Accepted (2026-11-29)

**Decision.** All logic in the API. Separate Staff, Member and Platform surfaces with their own scopes and OpenAPI documents. Member API derives tenant and member only from the token. Versioned contracts with CI breaking-change checks; cursor paging, ETags, idempotency, compression, client version check.
**Consequences.** The member portal and a future mobile app share the same Member API; web apps stay thin.

## ADR-015 — Frontend: Next.js apps, Tailwind CSS v4, shadcn/ui, monorepo, Vite tooling
**Status:** Accepted (2026-11-29)

**Decision.** pnpm + Turborepo monorepo with two Next.js apps (staff, portal) and shared packages (`ui` with shadcn components, `lib`, `api-client`, `config`). Tailwind CSS v4. Vite is used for tooling (Vitest, Storybook); shared packages avoid `next/*` imports so they also work in a Vite app. shadcn primitive library: **Base UI** (decided 2026-11-29; components use the `render` prop rather than `asChild`). SACCOs can set their own logo and primary colour.
**Consequences.** We own the component code (shadcn copies source); consistent design across both apps; Ethiopian date picker must be built in-house because the shadcn calendar is Gregorian only.

## ADR-016 — Member portal as a separate app on the Member API, view-only in Release 1
**Status:** Accepted (2026-11-29)

**Decision.** `apps/portal` is a separate Next.js app, mobile-first and installable as a PWA, using only the Member API, served on a **subdomain per SACCO** (`{sacco}.<portal-domain>`). Release 1 shows balances, history, statements, loans, schedules, guarantees and groups; self-service actions come later.
**Consequences.** Different host name, branding and security settings from the staff app; the same endpoints will serve the mobile app.

## ADR-017 — Hosting in Ethiopia; both Windows Server and Linux supported
**Status:** Accepted (2026-11-29)

**Decision.** Production runs at an Ethiopian hosting company; data and backups stay in Ethiopia. The system supports both Windows Server (IIS) and Linux (systemd + Nginx), with a tested deployment script for each.
**Consequences.** Only cross-platform libraries; no OS-specific paths or services in code; CI builds publishable artifacts for both. The hosting provider must support wildcard DNS/TLS for portal subdomains.

## ADR-018 — No SMS in Release 1
**Status:** Accepted (2026-11-29)

**Decision.** No SMS sending in Release 1. Notifications go to the member portal inbox and printable letters. Portal activation uses branch-issued one-time codes; second factor is an authenticator app (TOTP). An `ISmsSender` interface and the outbox are kept so SMS can be added later without changing business code.
**Consequences.** Members without portal access receive letters at the branch; password resets for members without email go through the branch.

## ADR-019 — Mobile app in Flutter, built on customer request
**Status:** Accepted (2026-11-29)

**Decision.** No mobile app now. When SACCO customers request it, build a Flutter member app on the existing Member API, with a Dart client generated from `member-v1.json`.
**Consequences.** The Member API must keep following the mobile-readiness rules ([13 API Design](13-api-design.md)) from day one. Ethiopian display dates in responses spare the app a calendar converter.

## ADR-020 — No platform billing in Release 1
**Status:** Accepted (2026-11-29)

**Decision.** SACCO customers pay a one-off licence or set-up fee (or the model is not decided yet). The platform has no subscription plans, invoicing or payment tracking for tenants; invoicing is done outside the system.
**Consequences.** Less to build. Tenant status (Active / Suspended) still lets the platform admin suspend a tenant manually. Members, accounts and transactions are already counted per tenant, so usage-based billing can be added later if the model changes.

## ADR-021 — Our own IAM, standards-compliant, no third-party identity framework
**Status:** Accepted (2026-12-22) — supersedes ADR-012

**Context.** The platform needs identity and access management for platform users, staff, members and, later, mobile apps and integrations. Options were OpenIddict, another identity product, or our own.
**Decision.** Build our own IAM module (`Sacco.Iam`): a full OAuth 2.0 / OpenID Connect authorization server plus directory, authentication (passwords, TOTP, passkeys, activation codes), sessions, RBAC with amount limits, segregation of duties, maker-checker, delegation and audit. It follows RFC 9700 and targets the FAPI 2.0 Security Profile (PAR, PKCE, private_key_jwt, DPoP). We write the protocol and policy code ourselves but **never our own cryptography**: primitives come only from .NET cryptography, Microsoft.IdentityModel (JOSE), ASP.NET Core Data Protection and Fido2NetLib (WebAuthn). Full specification: [15 IAM](15-iam.md).
**Consequences.** Full ownership and SACCO-specific features (tenants, activation codes, SoD, approvals) built in. It is the largest and most security-critical component for a one-developer team, so it gets its own phase (1A), RFC test vectors, attack tests, OpenID Foundation conformance runs and an external penetration test before go-live.

## ADR-022 — Corrections from the December 2026 backend research
**Status:** Accepted (2026-12-22)

**Context.** The research report ([SACCO backend design research](research/SACCO%20backend%20design%20research.md)) checked our backend design against current versions, FAPI 2.0 and other core banking systems. It found six problems where two sound decisions collide.
**Decision.**
1. **Refresh tokens (amends ADR-021):** for FAPI clients (our Next.js BFFs and the future mobile app, all confidential) refresh tokens are **not rotated**; they are bound to the client's authentication, with idle and absolute expiry, and revoked with the session (FAPI 2.0 §5.3.2.1, RFC 9449 §5). Client assertions must use the issuer as their only `aud` (RFC 10070).
2. **Tenant setting (amends ADR-001):** set per transaction with `set_config(..., true)`; fail-closed policy function; no `TransactionScope`; `ITenantConnectionFactory` for Dapper; `sacco_system` role for cross-tenant infrastructure.
3. **Rounding (amends ADR-005):** one `MoneyRounding` owner with explicit `MidpointRounding`; no money rounding in SQL; scale checks in the posting engine.
4. **Jobs (amends ADR-011):** Hangfire server in `Sacco.Worker`, outside IIS.
5. **Database version (amends ADR-002):** PostgreSQL 18 pinned; CI also on 19.
6. **Product versions (amends ADR-007/013):** every account pins its product version, part versions and settings snapshot; conversions are explicit, audited and simulated; Draft → Proof → Published.
**Consequences.** Docs 01, 03, 04, 05, 06, 08, 13, 15, 16, `CLAUDE.md` and the affected skills are updated. The report's other 14 recommendations are applied when the phase that needs them starts.

---

## Template

```
## ADR-NNN — Title
**Status:** Proposed | Accepted (date) | Superseded by ADR-XXX

**Context.**
**Decision.**
**Consequences.**
```
