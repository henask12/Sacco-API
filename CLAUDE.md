# CLAUDE.md — SACCO Core System

Instructions for Claude (Claude Code) working in this repository. Read this first in every session.

## What this project is

A **multi-tenant core system for Savings and Credit Cooperatives (SACCOs) in Ethiopia**. Each SACCO is a tenant with fully isolated data. Members hold shares, **blocked (compulsory) savings**, **voluntary savings** and other saving kinds, and take loans backed by **guarantors** and collateral. Every product and rule is **configurable**: new products — and new *kinds* of product (Iqub, group loans, balloon, seasonal, interest-free, …) — are built from a **parts catalog** without code changes. Members see their own history in a **member portal**; the API is designed so a **mobile app** can be added later without backend changes.

## Repositories

| Repository | Holds |
|---|---|
| **Sacco-API** (this one) | .NET backend, PostgreSQL scripts, the product documentation (`docs/`, the source of truth for both repositories), shared test fixtures, backend skills |
| **[Sacco-UI](https://github.com/henask12/Sacco-UI)** | Next.js staff app and member portal, shared UI packages, frontend docs (`docs/14`, `docs/17`, frontend plans and specs), and the API contract the UI is built against (`packages/api-client/specs/*.json`) — the backend must implement that contract |

Branching in both: `main` is always releasable. Every feature gets its own branch, `feature/<short-name>`, from `main`; it is merged back with `git merge --no-ff` after its tests and review pass, then the branch is deleted. No direct commits to `main` except merges.

The shared Ethiopian-calendar fixture `tests/fixtures/ethiopian-calendar.json` exists in both repositories; change both together.

## Source of truth

Read the relevant doc before changing behaviour. If code and docs disagree, stop and ask; do not silently pick one.

| Doc | Use it for |
|---|---|
| `docs/01-requirements.md` | What to build; requirement IDs (`FR-SAV-005`, `FR-PRD-004`, …) |
| `docs/02-master-data.md` | Configurable parameters |
| `docs/03-business-rules.md` | Formulas, rounding, worked examples (use them as test cases) |
| `docs/04-architecture.md` | Layers, tenancy, ledger, security, deployment |
| `docs/05-data-model.md` | Tables and columns |
| `docs/06-implementation-plan.md` | Phase scope and exit criteria |
| `docs/07-ethiopia-context.md` | Calendar, names, IDs, regulation |
| `docs/08-decisions.md` | Decisions already made — do not reopen Accepted ones without asking |
| `docs/09-open-questions.md` | Unknowns — never invent an answer; make it configurable and note it |
| `docs/11-product-engine.md` | Parts, slots, templates, conditions, simulator, adding a part |
| `docs/12-member-portal.md` | Portal scope, login, privacy rules |
| `docs/13-api-design.md` | API surfaces, auth, versioning, mobile-readiness checklist |
| [`docs/14-frontend.md`](https://github.com/henask12/Sacco-UI/blob/main/docs/14-frontend.md) (Sacco-UI) | Next.js apps, Tailwind + shadcn design system, shared components |
| `docs/15-iam.md` | Our own IAM: standards matrix, flows, tokens, authentication, access control, testing |
| `docs/16-developer-setup.md` | Local setup, database scripts, commands, CI |

## Stack (decided — see ADRs)

- **Backend:** ASP.NET Core Web API, .NET 10 LTS, C#, EF Core + Npgsql, **our own IAM** (`Sacco.Iam`: OAuth 2.0 / OIDC authorization server, FAPI 2.0 profile — no OpenIddict, Duende, Keycloak or ASP.NET Core Identity), Hangfire, FluentValidation, Serilog, QuestPDF, ClosedXML.
- **Database:** PostgreSQL 18 (pinned in every environment; CI also tests 19).
- **Frontend (in [Sacco-UI](https://github.com/henask12/Sacco-UI)):** pnpm + Turborepo monorepo: Next.js (App Router) apps `apps/staff` and `apps/portal`; Tailwind CSS v4 + shadcn/ui (Base UI primitives) in `packages/ui`; TanStack Query and Table; React Hook Form + Zod; next-intl (`en`, `am`). Vite for tooling only (Vitest, Storybook).
- **No Docker.** Never add Dockerfiles, docker-compose, devcontainers or Testcontainers.
- **Hosting:** Ethiopian hosting company; must run on both Windows Server (IIS) and Linux (systemd + Nginx) — no OS-specific code.
- **No SMS in Release 1.** Keep the `ISmsSender` interface and the outbox; do not add an SMS provider. Notifications go to the portal inbox and printable letters.
- **Mobile:** none now; a Flutter app later on the Member API — keep the Member API mobile-ready.

## Non-negotiable rules

1. **Tenant isolation.** Every tenant-owned entity implements `ITenantOwned` and has `TenantId`. Tenant comes only from the authenticated token — never from request body, query string or route. Never use `IgnoreQueryFilters()` outside reviewed platform code. Every new endpoint and job gets an isolation test. Unique indexes and FKs include `tenant_id`.
2. **Member scope.** Member API (`/api/v1/me/...`) takes the member only from the token (`ICurrentMember`); never accept a member ID from the client. Every Member API endpoint gets a member isolation test.
3. **API-first.** All business logic, validation, authorization and documents (PDFs) live in the .NET API. Next.js apps are thin BFFs: auth, proxy, rendering. Anything a screen shows comes from a documented endpoint, so a mobile app gets the same behaviour. Follow the checklist in `docs/13-api-design.md §13`.
4. **No product-specific code.** Never branch on product codes, template names or tenants. Behaviour comes from the composed product parts. A new kind of behaviour is a new **part** (see the `product-engine` skill), never an `if`.
5. **Money is `decimal`.** Never `float`, `double` or JS `number` for money or rates. Amounts `numeric(18,2)`, accruals `numeric(18,6)`, rates `numeric(9,6)` stored as fractions. Money crosses the API as strings.
6. **Only the posting engine moves money.** No direct balance updates. Every money movement produces a balanced journal via `IPostingEngine`. Journals are append-only; fix mistakes with reversals.
7. **Master data is effective-dated.** Resolve products, rates and fees through `IMasterDataResolver` for a date. Never edit a version that has been used; create a new version. Every account/loan pins its product version, part versions and settings snapshot; moving accounts to a new version is an explicit, audited conversion.
8. **No hard-coded business values.** Rates, limits, fees, day counts, grace days, guarantor counts — all come from master data, part settings or tenant settings.
9. **Maker-checker and audit.** Master data changes, reversals, large transactions and approvals go through the approval framework; all changes are audited.
10. **Idempotency.** Money-moving commands require an idempotency key; jobs are guarded by `job_runs`. Re-running must never post twice.
11. **Dates.** Store Gregorian `DateOnly` / UTC `DateTimeOffset`. Ethiopian calendar is display/input and schedule computation only. Use the tenant's business date for postings, not `DateTime.Now`.
12. **Rounding.** Only through the `MoneyRounding` service, at the points defined in `docs/03-business-rules.md §1`, with the tenant's rounding mode and an explicit `MidpointRounding`. Never `Math.Round` without a mode, never round money in SQL. Splits use the largest remainder method.
13. **Layers.** `Api → Application → Domain`; Infrastructure implements Application interfaces. Domain has no EF Core, ASP.NET or I/O references.
14. **Contracts.** No breaking changes inside `/api/v1`; CI's OpenAPI check must pass. The contract the UI is built against lives in Sacco-UI (`packages/api-client/specs/*.json`): the API must match it, and any contract change is made in both repositories (copy the spec to Sacco-UI and regenerate its client).
15. **IAM: own protocol, never own crypto.** All identity work follows `docs/15-iam.md` (RFC 9700, FAPI 2.0). Use only the allowed crypto libraries listed there; never write hashing, encryption, signing or random generation yourself. Every IAM change needs its RFC test vectors and attack tests, and must keep the OpenID conformance run green.

## Skills

Project skills live in `.claude/skills/` (shipped in `claude-skills/` — see README for the one-time move). Load the matching skill before working in its area:

| Skill | When |
|---|---|
| `sacco-domain` | Any savings, loan, guarantor, share, group, exit or dividend logic |
| `product-engine` | Products, templates, parts, conditions, simulator; adding a new part |
| `master-data` | Adding or changing any configurable parameter |
| `multi-tenancy` | New entities, queries, endpoints, jobs, migrations |
| `money-and-ledger` | Anything that changes a balance, posts a journal or rounds money |
| `api-design` | Any new or changed endpoint (surfaces, member scope, mobile readiness) |
| `iam` | Anything touching login, tokens, sessions, MFA, passkeys, roles, permissions, SoD or the authorization server |
| `dotnet-backend` | Any C# / API / EF Core / test work |
| `nextjs-frontend` | Any UI work — the skill lives in [Sacco-UI](https://github.com/henask12/Sacco-UI) |
| `batch-jobs` | Interest, penalties, delinquency, dormancy, period close, any scheduled job |

External skills for UI work (install once — see README):

| Skill | Use |
|---|---|
| `frontend-design` (Anthropic official plugin) | Visual direction, layout, typography — distinctive, non-generic UI |
| `shadcn` (official shadcn/ui skill) | Correct shadcn component usage, CLI and styling rules |

If they conflict: this file and project skills first, then `shadcn`, then `frontend-design`.

## Commands

```bash
# backend (from repo root)
dotnet restore
dotnet build -warnaserror
dotnet test
dotnet run --project src/Sacco.Api

# migrations (owner role connection string)
dotnet ef migrations add <Name> -p src/Sacco.Infrastructure -s src/Sacco.Api
dotnet ef database update -p src/Sacco.Infrastructure -s src/Sacco.Api

```

Frontend commands are in the Sacco-UI README (https://github.com/henask12/Sacco-UI#readme).

Local PostgreSQL is installed natively. Databases: `sacco_dev`, `sacco_test`. Roles: `sacco_owner` (migrations), `sacco_app` (application, subject to RLS). Set up with `scripts/setup-db.ps1` (Windows) or `scripts/setup-db.sh`; every tenant table's migration calls `sacco.enable_tenant_rls(...)`, journals/audit call `sacco.make_append_only(...)`.

## How to work

- **Plan first** for anything bigger than a small fix: list the requirement IDs touched, the files to change and the tests to add, then wait for approval.
- **Configuration before code.** For any new product request, first show how existing templates, parts and conditions cover it. Propose a new part only if they cannot.
- **Tests first for calculations.** Turn the worked examples in `docs/03-business-rules.md` into tests before implementing.
- Keep changes within one phase of `docs/06-implementation-plan.md` unless asked.
- Update docs in the same change when behaviour or a rule changes. Record design decisions as ADRs in `docs/08-decisions.md`.
- When something is unknown (regulation, a SACCO's policy), make it a configurable parameter with a safe default, and add the question to `docs/09-open-questions.md`.
- Before finishing: build with no warnings, all tests green, isolation tests updated, migrations reviewed, OpenAPI check green, API client regenerated if the API changed.

## Never

- Add Docker or container tooling.
- Use floating point for money or rates.
- Update or delete rows in `journal_entries`, `journal_lines` or `audit_log`.
- Read tenant or member identity from anything but the token.
- Set `app.tenant_id` per connection, or use `TransactionScope`: the tenant is set per transaction only (`set_config(..., true)`).
- Run Hangfire servers inside the API/IIS process: jobs run in `Sacco.Worker`.
- Add a third-party identity server or framework, or write custom cryptography.
- Put business rules in controllers, in Next.js route handlers or in React components.
- Write `if (product.Code == …)`, `switch` on template names, or tenant-specific branches.
- Commit secrets or real member data. Use generated test data only.
