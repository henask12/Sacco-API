# SACCO Core System (Ethiopia) — Project Documentation

A multi-tenant core system for Savings and Credit Cooperatives in Ethiopia: membership, shares, **blocked (compulsory) and voluntary savings** (plus fixed, recurring, goal, joint, group and Iqub-style rotating savings), loans with **guarantors** and collateral (including balloon, step, seasonal, group and interest-free loans), accounting, reporting and a **member portal**.

**New products and new kinds of product are created by configuration, without code changes**, through the product engine (parts, templates, conditions, simulator). The API is designed so a **mobile app** can be added later on the same endpoints.

**Stack:** ASP.NET Core Web API (.NET 10 LTS) · PostgreSQL · **our own IAM** (OAuth 2.0 / OpenID Connect, FAPI 2.0 profile) · Next.js apps (staff + portal) with Tailwind CSS v4 and shadcn/ui · Vite tooling (Vitest, Storybook) · `decimal` money · shared-database multi-tenancy with row-level security · no Docker.

**Status:** Phase 0 (Foundations) done for the backend: tenant-safe data access (EF filter and forced row-level security), the API host (errors, logging, health, one OpenAPI document per surface, ETags, idempotency, rate limiting) and the worker host, with 83 tests. Next: Phase 1A, our own sign-in (IAM). The frontend (staff app Modules 0 and 1a, working on sample data) lives in **[Sacco-UI](https://github.com/henask12/Sacco-UI)**. See [Developer Setup](docs/16-developer-setup.md).

**Repositories:** this one (backend, database, product docs) and [Sacco-UI](https://github.com/henask12/Sacco-UI) (Next.js apps). Branching: `main` plus one `feature/<name>` branch per feature, merged back with `--no-ff` after review.

## Documents

| # | Document | What's in it |
|---|---|---|
| 01 | [Requirements](docs/01-requirements.md) | Scope, roles, functional requirements with IDs (incl. product engine and portal), non-functional requirements, acceptance criteria |
| 02 | [Master Data](docs/02-master-data.md) | Configurable parameters: tenant settings, share, saving, loan, rate, fee, penalty, guarantor, collateral, approval, GL mapping, templates, groups, conditions |
| 03 | [Business Rules](docs/03-business-rules.md) | Formulas and worked examples: interest, eligibility, schedules (incl. balloon, step, seasonal…), penalties, guarantors, Iqub, group loans, calendar, exit, dividends |
| 04 | [Architecture](docs/04-architecture.md) | Stack, layers, API-first design, multi-tenancy with RLS, ledger, versioning, security, jobs, deployment without Docker |
| 05 | [Data Model](docs/05-data-model.md) | Logical tables by module, incl. product engine, groups, portal and identity |
| 06 | [Implementation Plan](docs/06-implementation-plan.md) | Phases 0–11 with deliverables and exit criteria, testing strategy, working with Claude, risks |
| 07 | [Ethiopia Context](docs/07-ethiopia-context.md) | Regulation, calendar, names, IDs, payments, infrastructure — with items to confirm |
| 08 | [Decisions (ADRs)](docs/08-decisions.md) | Accepted and proposed architecture decisions |
| 09 | [Open Questions](docs/09-open-questions.md) | What still needs an answer, by phase and owner |
| 10 | [Glossary](docs/10-glossary.md) | SACCO, accounting, technical and Ethiopian terms |
| 11 | [Product Engine](docs/11-product-engine.md) | Parts catalog, templates, conditions, simulator, how to add a part — new products without code |
| 12 | [Member Portal](docs/12-member-portal.md) | What members see, login, privacy rules, acceptance criteria |
| 13 | [API Design](docs/13-api-design.md) | API surfaces, OIDC auth, versioning, paging, errors, reliability, mobile-readiness checklist |
| 14 | [Frontend](https://github.com/henask12/Sacco-UI/blob/main/docs/14-frontend.md) | Next.js apps, Tailwind + shadcn design system, monorepo layout, shared components, schema-driven forms |
| 15 | [IAM](docs/15-iam.md) | Our own identity and access management: standards compliance matrix, OAuth/OIDC flows, tokens, MFA and passkeys, roles and SoD, testing and conformance |
| 16 | [Developer Setup](docs/16-developer-setup.md) | Install, database setup, frontend commands, CI — no Docker |
| 17 | [Amharic Terminology](https://github.com/henask12/Sacco-UI/blob/main/docs/17-amharic-terminology.md) | Approved English ↔ Amharic wording for every screen: roles, statuses, actions, SACCO terms |

## Claude setup

### Project files

| File | Purpose |
|---|---|
| [CLAUDE.md](CLAUDE.md) | Project instructions Claude Code loads automatically |
| [claude-skills/sacco-domain](claude-skills/sacco-domain/SKILL.md) | Savings, loans, guarantors, groups, shares, exit rules |
| [claude-skills/product-engine](claude-skills/product-engine/SKILL.md) | Building products from parts; adding a new part |
| [claude-skills/master-data](claude-skills/master-data/SKILL.md) | Effective-dated, maker-checker configuration |
| [claude-skills/multi-tenancy](claude-skills/multi-tenancy/SKILL.md) | Tenant isolation checklist (EF filters + RLS) |
| [claude-skills/money-and-ledger](claude-skills/money-and-ledger/SKILL.md) | Decimal, rounding, posting engine, reversals |
| [claude-skills/api-design](claude-skills/api-design/SKILL.md) | API surfaces, member scope, mobile readiness |
| [claude-skills/iam](claude-skills/iam/SKILL.md) | Building and changing our own IAM safely and compliantly |
| [claude-skills/dotnet-backend](claude-skills/dotnet-backend/SKILL.md) | .NET API, EF Core, migrations, tests without Docker |
| [claude-skills/nextjs-frontend](https://github.com/henask12/Sacco-UI/blob/main/claude-skills/nextjs-frontend/SKILL.md) | Next.js apps, Tailwind + shadcn, money and Ethiopian date components, schema forms, i18n |
| [claude-skills/batch-jobs](claude-skills/batch-jobs/SKILL.md) | Hangfire, per-tenant idempotent jobs, end-of-day order |

### One-time setup

1. **Move the project skills** into the folder Claude Code reads (`.claude/skills/`). From `D:\Personal\SACCO` in PowerShell:

   ```powershell
   New-Item -ItemType Directory -Force .claude | Out-Null
   Move-Item claude-skills .claude\skills
   ```

   If you already moved an older copy, replace it: `Remove-Item -Recurse .claude\skills; Move-Item claude-skills .claude\skills`.

2. **Install the external frontend skills** (inside Claude Code, in this folder):

   ```text
   /plugin install frontend-design@claude-plugins-official
   ```

   ```powershell
   npx skills add https://github.com/shadcn-ui/ui --skill shadcn
   ```

   Optional — the official shadcn MCP server, so Claude can search and add registry components:

   ```powershell
   claude mcp add shadcn -- npx shadcn@latest mcp
   ```

   Review any third-party skill before using it.

3. Open this folder in Claude Code. `CLAUDE.md` loads automatically, and Claude picks up each skill when a task matches its description. You can also name one directly (for example, "use the product-engine skill").

## Suggested next steps

1. Answer Q19 (commercial model) and take the regulatory and legal questions in [09 Open Questions](docs/09-open-questions.md) to the ECC, a lawyer and an auditor.
2. Confirm the remaining proposed ADRs in [08 Decisions](docs/08-decisions.md) (engineering defaults ADR-006 to ADR-011).
3. Start [Phase 0](docs/06-implementation-plan.md#phase-0--foundations) with Claude: *"Read CLAUDE.md and docs/06-implementation-plan.md Phase 0. Propose the task breakdown before writing any code."*
