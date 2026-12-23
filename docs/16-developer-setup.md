# 16 — Developer Setup (no Docker)

**Status:** Phase 0 in progress (2026-12-22)
**Related:** [04 Architecture](04-architecture.md) · [06 Implementation Plan](06-implementation-plan.md) · [CLAUDE.md](../CLAUDE.md)

Everything runs natively on Windows or Linux. Versions are pinned so every machine and the CI behave the same.

## 1. Install

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0 (feature band ≥ 100) | Pinned in `global.json` |
| Node.js | 22 LTS (≥ 22.12) | Pinned in `.nvmrc` |
| pnpm | 10.28 | `corepack enable` (or `npm i -g pnpm@10.28.0`); pinned in Sacco-UI `package.json` (frontend only) |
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

## 3. Frontend

The Next.js apps (staff back office and member portal) live in the **[Sacco-UI](https://github.com/henask12/Sacco-UI)** repository. Its README has the install steps, commands, sample-data mode (development sign-in, sandbox per browser, trying maker-checker) and the Subframe design project.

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
