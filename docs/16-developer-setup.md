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

Needs the .NET 10 SDK (`global.json` pins it) and the database from §2. From the repository root:

```bash
dotnet tool restore                 # dotnet-ef, pinned in .config/dotnet-tools.json
dotnet build Sacco.slnx -warnaserror
dotnet test --solution Sacco.slnx   # Microsoft.Testing.Platform (set in global.json)
```

**Connection strings come from environment variables, never from files in the repository:**

| Variable | Role and database | Used by |
|---|---|---|
| `ConnectionStrings__SaccoApp` | `sacco_app` on `sacco_dev` (row-level security applies) | the API (`src/Sacco.Api`) |
| `SACCO_OWNER_CONNECTION` | `sacco_owner` on `sacco_dev` | `dotnet ef` — applying migrations |
| `SACCO_TEST_OWNER` | `sacco_owner` on `sacco_test` | the tests: drop, migrate and seed |
| `SACCO_TEST_APP` | `sacco_app` on `sacco_test` | the tests: everything the application does |

Windows (PowerShell), for the current session:

```powershell
$env:SACCO_TEST_OWNER = 'Host=localhost;Port=5432;Database=sacco_test;Username=sacco_owner;Password=<owner password>'
$env:SACCO_TEST_APP   = 'Host=localhost;Port=5432;Database=sacco_test;Username=sacco_app;Password=<app password>'
```

Linux / macOS: `export SACCO_TEST_OWNER='Host=…'` and so on.

**Database changes.** Apply migrations to `sacco_dev`:

```bash
dotnet ef database update -p src/Sacco.Infrastructure -s src/Sacco.Infrastructure
```

To add one: `dotnet ef migrations add <Name> -p src/Sacco.Infrastructure -s src/Sacco.Infrastructure -o Persistence/Migrations`. A migration that creates a table with `tenant_id` must end with `migrationBuilder.Sql("SELECT sacco.enable_tenant_rls('sacco.<table>');")`. The test `every_tenant_table_has_forced_rls_and_the_isolation_policy` fails the build if one doesn't.

**Running the API.** `dotnet run --project src/Sacco.Api` with `ASPNETCORE_ENVIRONMENT=Development` and `ConnectionStrings__SaccoApp` set. `/health/live` and `/health/ready` (database) answer anonymously. In Development the contracts are served at `/openapi/staff-v1.json`, `/openapi/member-v1.json` and `/openapi/platform-v1.json`.

**OpenAPI documents.** Every build writes them to `src/Sacco.Api/openapi/` (one per surface; an endpoint without a surface is in none). Commit them with the change that altered them. CI fails if they are out of date and, on pull requests, if they break the contract on `main` (oasdiff). The frontend client in [Sacco-UI](https://github.com/henask12/Sacco-UI) is generated from these files.

**How the tests use the database.** All test projects share `sacco_test`. Each one waits for a PostgreSQL advisory lock, drops the `sacco` tables, migrates from scratch and seeds two tenants, so runs never overlap or see each other's data. Never point the test variables at a database you want to keep.

**Settings worth knowing** (in `appsettings.json` or as `Section__Key` environment variables):

- `RateLimiting:PermitLimit` (default 600) and `RateLimiting:WindowSeconds` (default 60): requests per signed-in user, or per address for anonymous calls.
- Behind the hosting company's reverse proxy, the forwarded-headers middleware must be configured with the proxy's address before go-live. Otherwise every anonymous caller shares one rate-limit window and logs show the proxy's address.
- The worker (`src/Sacco.Worker`) is a host only in Phase 0. Its jobs arrive with their modules.

## 5. Shared test fixtures

`tests/fixtures/ethiopian-calendar.json` holds 672 Ethiopian ↔ Gregorian cases (generated with the Dershowitz–Reingold algorithm and checked against real dates such as Genna and Enkutatash). The C# calendar tests (`tests/Sacco.Domain.Tests`) and the TypeScript library tests in Sacco-UI both run every case. The two repositories each keep a copy, so change both together.

## 6. CI

The workflow is shipped as `ci/github-ci.yml` (remote tools can't write into `.github`). Move it once:

```powershell
New-Item -ItemType Directory -Force .github\workflows | Out-Null
Move-Item ci\github-ci.yml .github\workflows\ci.yml
```

It runs on every push and pull request:

- **database** — installs PostgreSQL 18 and 19 (matrix), runs `scripts/setup-db.sh` and the RLS isolation test;
- **web** — install, generated clients up to date, lint, typecheck, unit tests, builds, Storybook build, Playwright e2e;
- **backend** — installs PostgreSQL 18 and runs the setup script, then `dotnet tool restore`, build with warnings as errors, all tests (including the RLS and pool-reuse tests against the real database), a check that the committed OpenAPI documents are current, and on pull requests a breaking-change check of each document against `main` (oasdiff).
