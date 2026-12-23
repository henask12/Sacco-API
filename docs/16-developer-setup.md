# 16 — Developer Setup (no Docker)

**Status:** Phase 0 in progress (2026-12-22)
**Related:** [04 Architecture](04-architecture.md) · [06 Implementation Plan](06-implementation-plan.md) · [CLAUDE.md](../CLAUDE.md)

Everything runs natively on Windows or Linux. Versions are pinned so every machine and the CI behave the same.

## 1. Install

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0 (feature band ≥ 100) | Pinned in `global.json` |
| Node.js | 22 LTS (≥ 22.12) | Pinned in `.nvmrc` |
| pnpm | 10.28 | `corepack enable` (or `npm i -g pnpm@10.28.0`); pinned in `web/package.json` |
| PostgreSQL | **18** (pinned; CI also tests 19) | Include the command-line tools (`psql`) and add them to PATH |
| Git | any recent | |
| Chrome or Chromium | any recent | For end-to-end tests (`PW_CHANNEL=chrome`) or run `pnpm exec playwright install chromium` |

## 2. Database

Creates the roles `sacco_owner` (migrations), `sacco_app` (application, always subject to row-level security) and `sacco_system` (worker only, for cross-tenant infrastructure such as the outbox relay), the databases `sacco_dev` and `sacco_test`, the `sacco` schema and the security helpers, then runs the isolation test.

**Windows (PowerShell):**

```powershell
.\scripts\setup-db.ps1                      # asks for the two passwords; psql asks for the postgres password
```

**Linux / macOS:**

```bash
scripts/setup-db.sh                          # or set PGHOST/PGPORT/PGUSER/PGPASSWORD first
```

The last line must say `ALL RLS CHECKS PASSED`. The scripts are safe to re-run.

What the database enforces (`db/setup/01-database-security.sql`):

- `sacco.enable_tenant_rls(table)` — enables and **forces** RLS with the `tenant_isolation` policy (`tenant_id = sacco.current_tenant_id()`); used by every migration that creates a tenant-owned table.
- `sacco.make_append_only(table)` — blocks `UPDATE`/`DELETE` for journals, audit and security events.
- `sacco.current_tenant_id()` — reads `app.tenant_id`; returns `NULL` when unset, so nothing is visible (fail closed).

## 3. Frontend (`web/`)

```bash
cd web
pnpm install
pnpm dev                     # staff app on http://localhost:3000, portal on http://localhost:3001
NEXT_PUBLIC_API_MODE=mock pnpm --filter @sacco/staff dev   # staff app on sample data (no API needed)
pnpm lint
pnpm typecheck
pnpm test                    # Vitest (money, calendar, components)
pnpm build                   # production builds (standalone, with assets copied)
pnpm storybook               # component workshop on http://localhost:6006
pnpm e2e                     # Playwright: smoke tests on the production builds (run pnpm build first)
                             # and screen tests on the staff app in sample-data mode (started automatically)
pnpm generate:api            # regenerate API clients (set SACCO_API_URL once the .NET API runs)
```

Layout:

```
web/
├─ apps/staff        Next.js back office (default English)
├─ apps/portal       Next.js member portal (default Amharic, mobile-first)
├─ packages/config   TypeScript and ESLint configs
├─ packages/lib      money (decimal.js) and Ethiopian calendar — no Next.js imports
├─ packages/ui       Tailwind v4 theme, SACCO components (MoneyText, DateText), Storybook
├─ packages/api-client  typed clients generated from the OpenAPI specs (specs/*.json are binding contracts)
├─ packages/mocks    sample data: Mock Service Worker handlers for the contracts (development only)
└─ e2e/              Playwright tests
```

### Sample-data mode (until the .NET API exists)

- Start the staff app with `NEXT_PUBLIC_API_MODE=mock`. The server answers its own API calls from `packages/mocks` (deterministic Ethiopian sample data) and a yellow "Sample data" banner shows on every page.
- Open http://localhost:3000 — you are sent to **Development sign-in** (`/en/dev/sign-in`). Pick a role (Teller / Cashier, Manager, Auditor, …, or "No module access") to see the screens with that role's permissions. Choose again at any time to switch roles.
- The sign-in page and the sample data exist only in this mode. A normal build swaps `@sacco/mocks` for an empty stub (`apps/staff/lib/no-sample-data.ts`); `node scripts/check-no-sample-data.mjs apps/staff/.next` proves it (CI runs it). A production build made with `NEXT_PUBLIC_API_MODE=mock` refuses to start.
- Routes the sample data doesn't cover yet answer `404 MOCK_ROUTE_NOT_IMPLEMENTED`.
- **Each browser has its own copy of the sample data.** Sign-in sets a `sacco_dev_sandbox` cookie; changes you make (settings, branches, approvals) live in that copy until the server restarts. Signing out keeps the cookie, so your changes survive a role switch. Use a private window, or clear the cookie, for fresh data. The server keeps at most 100 copies and drops the least recently used.
- **Trying maker-checker.** Changes to settings wait for a second person. Sign in as **Tenant Admin**, change something and submit it; then sign in again as **Manager** (same browser) and approve or return it in **Approvals** (the count in the top bar links there). The Tenant Admin can't approve their own change, and the Manager can't edit settings.
- **After editing code, restart the dev server** if pages start failing with `fetch failed … sacco-mock.local`: a hot reload can drop the sample-data hook (known issue, builds and tests are not affected).

Production run (no Docker): after `pnpm build`, deploy `apps/<app>/.next/standalone` and start it with `node apps/<app>/server.js` (environment: `PORT`, `HOSTNAME`). Static assets are already copied in by the `postbuild` step. `/api/health` answers `{"status":"ok"}` for health checks.

### Design (Subframe)

- Project **SACCO Core** — projectId `366eb3f00057` — https://app.subframe.com/366eb3f00057
- Its theme was imported from `web/packages/ui/src/styles/globals.css` (36 colour tokens in light and dark, radius 8px, type scale caption/body/heading-1…3/figure). When a token changes in code, change it in Subframe too.
- The pinned design document "SACCO design rules" holds the visual direction, anti-goals and the known gaps (Noto Sans Ethiopic is not uploaded to Subframe; tabular figures and Amharic line height are code-only).

## 4. Backend (.NET)

Not created yet: the .NET solution follows once the build environment can reach the .NET SDK and NuGet (see the Phase 0 notes in [06 Implementation Plan](06-implementation-plan.md)). `global.json` and `Directory.Build.props` are already in place (nullable on, warnings as errors, analyzers).

## 5. Shared test fixtures

`tests/fixtures/ethiopian-calendar.json` holds 672 Ethiopian ↔ Gregorian cases (generated with the Dershowitz–Reingold algorithm and checked against real dates such as Genna and Enkutatash). The TypeScript library tests use it now; the C# calendar tests must use the same file.

## 6. CI

The workflow is shipped as `ci/github-ci.yml` (remote tools can't write into `.github`). Move it once:

```powershell
New-Item -ItemType Directory -Force .github\workflows | Out-Null
Move-Item ci\github-ci.yml .github\workflows\ci.yml
```

It runs on every push and pull request:

- **database** — installs PostgreSQL 18 and 19 (matrix), runs `scripts/setup-db.sh` and the RLS isolation test;
- **web** — install, generated clients up to date, lint, typecheck, unit tests, builds, Storybook build, Playwright e2e;
- **backend** — switches on automatically when the .NET solution file exists.
