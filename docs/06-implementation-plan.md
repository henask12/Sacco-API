# 06 — Implementation Plan

**Status:** Draft v0.2 (2026-11-29)
**Related:** [01 Requirements](01-requirements.md) · [04 Architecture](04-architecture.md) · [11 Product Engine](11-product-engine.md) · [12 Member Portal](12-member-portal.md) · [13 API Design](13-api-design.md) · [14 Frontend](https://github.com/henask12/Sacco-UI/blob/main/docs/14-frontend.md) · [CLAUDE.md](../CLAUDE.md)

Team: **one full-stack developer working with Claude Code** (Q21). Durations are relative sizes (S, M, L, XL). Each phase ends with a demo, automated tests passing and the exit criteria met. Phases 0–10 form Release 1. There is no pilot SACCO yet (Q1): defaults come from published SACCO rules, and the first customer confirms them.

---

## Phase overview

| # | Phase | Size | Depends on | Main skills (`.claude/skills`) |
|---|---|---|---|---|
| 0 | Foundations (backend, frontend monorepo, CI) | M | — | dotnet-backend, multi-tenancy, nextjs-frontend |
| 1A | **Own IAM**: OAuth 2.0 / OIDC authorization server (FAPI 2.0 profile), authentication, sessions, RBAC, SoD, audit | XL | 0 | iam, dotnet-backend, multi-tenancy |
| 1 | Tenancy, master data core, ledger core, **product engine framework** | XL | 0, 1A | multi-tenancy, master-data, money-and-ledger, product-engine, api-design |
| 2 | Members, KYC, custom fields, shares | M | 1 | sacco-domain, dotnet-backend, nextjs-frontend |
| 3 | Savings parts (blocked, voluntary, fixed, recurring, goal, joint, minor) and teller | L | 2 | product-engine, sacco-domain, money-and-ledger |
| 4 | Loan parts (all interest methods and schedule shapes, tranches, third-party disbursement) | XL | 3 | product-engine, sacco-domain, money-and-ledger |
| 5 | Guarantors, collateral, delinquency | L | 4 | sacco-domain |
| 6 | Batch jobs, period close, year-end | L | 3, 4, 5 | batch-jobs, money-and-ledger |
| 7 | Groups: Iqub rotating savings, solidarity group loans | L | 5, 6 | product-engine, sacco-domain |
| 8 | Interest-free parts: Murabaha, Qard Hasan, profit-share savings | M | 4, 6 | product-engine, money-and-ledger |
| 9 | Member portal (view-only) on the Member API | L | 3–7 | api-design, nextjs-frontend |
| 10 | Payroll check-off, reporting, hardening, UAT, go-live | L | 1–9 | all |
| 11 | Release 2: mobile app, portal self-service, payments, SMS, Fayda, revolving credit | XL | 10 | all |

## Delivery with one full-stack developer

- **Strict phase order.** Finish and test a phase before starting the next; no parallel half-built modules.
- **Claude does the volume, the developer owns the decisions.** Plan each task with Claude, review every change, keep the tests as the safety net.
- **Keep operations simple:** one API process (HTTP + identity + jobs), two Next.js apps, one PostgreSQL server, scripted deployment.
- **Automate checks early** (Phase 0): CI, isolation tests, OpenAPI check, formula tests. With one person there is no second reviewer, so the automated checks are the reviewer.
- **Optional earlier go-live.** Phases 0–6, 9 and 10 make the smallest complete system to sell. Phase 7 (Iqub, group loans) and Phase 8 (interest-free) only add parts to the existing engine, so they can ship as updates after the first go-live without redesign. Scope stays as agreed unless you choose this.

---

## Phase 0 — Foundations

**Goal:** a running, tested skeleton everyone builds on.

**Progress (2026-12-22):**
- Done and verified: repository settings (`global.json`, `Directory.Build.props`, `.editorconfig`), PostgreSQL setup scripts with RLS and append-only helpers (isolation test passes, and fails when RLS is removed), Ethiopian calendar fixture (672 cases), frontend monorepo (staff + portal apps, Tailwind v4 theme, Ethiopic fonts, `en`/`am`), money and calendar libraries (702 tests), SACCO components, Storybook, Playwright smoke tests (7 passing), CI workflow.
- Since done: the .NET solution (see "Backend Phase 0" below) and the shadcn components.

**Frontend Module 0 — design system and staff shell (2026-12-22)** — plan `docs/superpowers/plans/2026-12-22-module-0-design-system-and-shell.md` in [Sacco-UI](https://github.com/henask12/Sacco-UI):
- Done: Subframe project "SACCO Core" (theme = our tokens, design rules, component sheet, shell, page patterns; approved by the owner on 2026-12-23); Amharic word list `docs/17` (owner review pending); staff contract `GET /api/v1/session`; permission and role catalogue; sample-data mode (`packages/mocks`, Mock Service Worker) with development sign-in; BFF proxy; SACCO components (MoneyInput, RateInput, EthDatePicker with 13-month grid, DataTable on TanStack Table 9, StatusBadge for every status in the requirements, alerts, page patterns); staff shell (sidebar with icon rail on tablets, top bar with branch, business date in both calendars, approvals count, language and calendar switches, phone menu); error, not-found and no-access pages in both languages; any 401 from the API sends the user to sign-in.
- Checks: 807 unit tests, 37 Playwright tests (incl. axe accessibility in English and Amharic, top bar at six laptop widths), production bundle proven free of sample data (`scripts/check-no-sample-data.mjs`, in CI).
- Done since: shadcn primitives (base-nova style on Base UI) added with the official CLI (Module 0 Task 7). Still open: the owner's review of the Amharic wording.
- Risks named in the plan and the tests that cover them:

  | Risk | Covered by |
  |---|---|
  | Long Amharic labels overflow | `shell.test.tsx` "truncates a long Amharic label and keeps the full text available"; e2e "Amharic shell has no horizontal overflow at 360px" |
  | Pagume and leap-year dates | `shell.test.tsx` "shows Pagume 6, 2015 for 2023-09-11"; `month-grid.test.ts` "has 6 days of Pagume in a leap year"; `eth-date-picker.test.tsx` "offers Pagume 6 in 2015 but not in 2016" |
  | Expired session on any page or call | e2e "an expired session returns to the sign-in page, not an error page"; `session-expiry.test.ts` (server and browser clients call onExpired on any 401); `mocks.test.ts` "an expired session answers 401 AUTH_SESSION_EXPIRED on every route" |
  | Suspended SACCO or non-staff account (403) | e2e "a suspended SACCO shows a no-access page with a way to sign out, not an error page" |
  | User with no module permissions | e2e "a user with no module permissions sees the explanation on the page at 390/800/1280px" |
  | Sample data in a production build | `api-mode.test.ts` "refuses sample-data mode in production"; `check-no-sample-data.mjs` (CI); e2e smoke "the development sign-in does not exist outside sample-data mode"; checked by hand: a production server built in sample-data mode exits with code 1 (no automated test) |

**Frontend Module 1a — approvals and organisation settings (2026-12-23)** — plan `docs/superpowers/plans/2026-12-23-module-1a-approvals-and-organisation-settings.md` in [Sacco-UI](https://github.com/henask12/Sacco-UI), merged to `main`:
- Done: maker-checker built once and reused (change requests answer `202`; nothing changes until a different user approves); approvals inbox (To decide / Submitted by me / All) and change request page with the before/after diff and decisions; history sheet (who, when, IP, before and after) on organisation and branch pages; settings index; organisation settings (SACCO details read-only, calendar, fiscal year start, working days, holiday shift rule, rounding, day count, accounting basis, taxes and reserves, default language); branches (list, record, form with region → zone → woreda); the ten reference lists with add/edit/activate/deactivate; holidays by Ethiopian or Gregorian year with add/edit/remove. Staff API contract for approvals, audit, tenant settings, branches, lookups, reference lists and holidays (incl. `GET /api/v1/holidays/{id}` for its ETag); sample data keeps one copy per browser (sandbox cookie) so a role switch sees the same changes.
- Checks: 865 unit tests, 79 Playwright tests (axe in English and Amharic on every new page, 390px phone layouts), both builds, Storybook, production bundle free of sample data. A fresh whole-branch review found no critical issues; its six important findings were fixed with tests (see the plan's ledger).
- Still open: the owner's approval of the Module 1a Subframe designs (built before that approval, by the owner's "continue all approved now"); the owner's review of the Amharic wording (`docs/17`, 420 entries, all draft); the owner's decision on what "Return for correction" does (docs/02 §1.1 says the change goes back to the maker as an editable draft; this slice treats it like a rejection with a reason); the .NET API that will replace the sample data.
- Risks named in the plan and the tests that cover them:

  | Risk | Covered by |
  |---|---|
  | Two staff edit the same record | e2e "editing a branch someone else just changed asks to reload and keeps the typed values"; `query.test.tsx` "a 412 answer puts the form in the stale state and keeps the typed values"; `handlers.test.ts` "a stale If-Match answers 412 and a missing one 428" |
  | Double click or retry on "Submit for approval" | `query.test.tsx` "keeps the same Idempotency-Key when a submission is retried, and a new one after success"; `handlers.test.ts` "the same Idempotency-Key creates one change request" |
  | A record already has a pending change | e2e "a branch with a pending change cannot be edited again", "deactivating a branch waits for approval", "changing the holiday shift rule creates a pending change and locks the form"; `handlers.test.ts` "an edit while a change is pending answers 409 MD_CHANGE_PENDING" |
  | The maker opens their own pending request | e2e "the maker sees their own request without decision buttons"; `handlers.test.ts` "the maker cannot approve their own change: 422 APR_SELF_APPROVAL" |
  | Someone else decides the request while it is open | e2e "a request decided elsewhere shows its final status instead of failing"; `handlers.test.ts` "a decided request answers 409 APR_ALREADY_DECIDED" |

**Backend Phase 0 — foundations (2026-12-23)** — plan `docs/superpowers/plans/2026-12-23-phase-0-backend-foundations.md`, branch `feature/phase-0-backend-foundations`, merged to `main`:
- Done: solution (`Sacco.slnx`) with Domain, Application, Infrastructure, Iam, Iam.Validation, Api, Worker and four test projects; central package management on the .NET 10 package line; banned APIs (parameterless rounding, `TransactionScope`, `DateTime.Now`); layer rules as tests. Money kernel (`MoneyRounding`, `DecimalMath.Power`, largest-remainder allocation). Ethiopian calendar and strict ISO dates. Tenant safety in three layers: the named EF filter, `TenantId` stamping that refuses cross-tenant changes, and `app.tenant_id` set per transaction (`set_config(…, true)`) under forced RLS. First migrations (`tenants`, `branches`, `idempotency_records`). `ITenantConnectionFactory` for raw SQL. API host: Serilog (JSON, correlation ID on every event), ProblemDetails with `code` and `traceId` for every error, tenant only from the token's `tenant_id` claim, staff/member/platform surfaces, one transaction per request, `/health/live` and `/health/ready`, one OpenAPI document per surface (generated at build, committed), strict JSON with money as strings, compression, rate limiting, ETags with 304 and If-Match (428/412), Idempotency-Key with stored and replayed answers (the claim, the work and the answer commit in one transaction; a refusal keeps its answer but none of its changes; a key belongs to one caller). Worker host. CI backend job.
- Checks: 83 tests (domain 9 incl. all 672 calendar cases, architecture 3, database 12, API 59), each new behaviour also shown to fail when its code is broken (mutations listed in the plan's ledger). A fresh whole-branch review found one critical and six important issues (idempotency atomicity and client disconnects, returned refusals committing, keys shared between callers, the CI file, unbounded response buffering, coded 5xx errors echoing their message); all were fixed with tests that failed first.
- Still open: pushing to GitHub (needs the Claude GitHub App on the repositories); moving `ci/github-ci.yml` into `.github/workflows`; running the tests on PostgreSQL 18 (this environment has 16; CI uses 18); forwarded headers for the hosting company's proxy (before go-live).
- Exit criteria and the tests that show them:

  | Exit criterion | Shown by |
  |---|---|
  | `dotnet test` passes in CI | the CI backend job (`dotnet test --solution Sacco.slnx`) |
  | Ethiopian ↔ Gregorian conversion passes the same table in C# and TypeScript | `matches_every_case_in_the_shared_fixture`, `pagume_has_six_days_only_in_leap_years` (C#); the calendar tests in Sacco-UI (TypeScript) |
  | A tenant-owned entity is filtered by EF **and** blocked by RLS | `ef_filter_returns_only_the_current_tenants_branches`, `rls_blocks_another_tenants_rows_even_without_the_ef_filter`, `nothing_is_visible_without_a_tenant`, `nothing_is_visible_without_a_transaction` |
  | Storybook shows MoneyInput, EthDatePicker and the theme | Sacco-UI (Module 0) |

- Risks named in the plan and the tests that cover them:

  | Risk | Covered by |
  |---|---|
  | A pooled connection carries one tenant's setting into another's request | `pool_reuse_never_leaks_the_previous_tenant` (one physical connection, no reset on return), `the_tenant_setting_ends_with_the_transaction` |
  | A request without a tenant reaches tenant data | `tenant_endpoint_needs_a_principal_and_a_tenant` (401 AUTH_REQUIRED, 403 TENANT_REQUIRED), `tenant_never_comes_from_the_query_or_headers` |
  | A new table without RLS | `every_tenant_table_has_forced_rls_and_the_isolation_policy` |
  | The same Idempotency-Key with another body, or from another tenant | `the_same_key_with_another_body_is_refused` (422 IDEMPOTENCY_KEY_REUSED), `keys_are_per_tenant` |
  | A refused request leaves changes behind, or a retry repeats the work | `a_refusal_keeps_its_answer_but_none_of_its_changes`, `a_returned_refusal_keeps_its_answer_but_none_of_its_changes`, `a_returned_refusal_rolls_back_without_idempotency`, `a_replayed_key_returns_the_first_answer_and_creates_once`, `a_4xx_answer_is_stored_and_replayed` |
  | The client drops or the server fails after the work, on a poor network | `a_client_that_drops_after_the_work_gets_a_full_answer_on_retry`, `a_failure_while_writing_the_answer_keeps_nothing` |
  | Two identical requests at once | `a_duplicate_that_arrives_while_the_first_runs_gets_its_answer`, `a_duplicate_that_waits_too_long_is_told_to_retry` (409 IDEMPOTENCY_IN_PROGRESS) |
  | Another user, or another query, under the same key | `another_user_cannot_replay_my_key`, `the_same_key_with_another_query_is_refused` |
  | A large GET held whole in memory | `a_large_response_is_streamed_without_a_hash_etag` |
  | Money read wrongly (number instead of string, split buffers, silent rounding) | `money_round_trips_as_a_string`, `reads_a_decimal_string_split_across_segments`, `refuses_anything_but_a_plain_decimal_string` |
  | An endpoint without a surface leaks into a contract | `each_document_holds_only_its_surface` |
  | Two staff edit the same record | `update_needs_a_matching_if_match` |
  | A crash leaks internals or personal data to the client | `unexpected_error_is_a_500_problem_without_internals_and_is_logged`, `a_coded_error_with_a_5xx_status_is_an_unexpected_error`, `a_not_found_built_with_an_inner_exception_stays_404_and_quiet` |

Deliverables:
- Git repository with the backend structure in [04 Architecture §3](04-architecture.md#3-backend-structure-modular-monolith-with-clean-layers).
- .NET solution (Api, Worker, Iam, Iam.Validation, Application, Domain, Infrastructure, test projects), central package management (`Directory.Packages.props`), `global.json`, nullable enabled, warnings as errors, analyzers, `.editorconfig`.
- Local PostgreSQL 18 setup script (create `sacco_dev`, `sacco_test`, roles `sacco_owner`, `sacco_app` and `sacco_system`).
- EF Core DbContext, first migration, `ITenantOwned`, named tenant query filter, `TenantId` stamping interceptor, RLS migration helper, per-transaction tenant interceptor (`set_config(..., true)`), `ITenantConnectionFactory` for Dapper, pool-reuse and RLS-catalogue tests.
- Serilog, ProblemDetails with error codes, correlation ID, health checks, **three OpenAPI documents** (staff, member, platform), compression, rate limiting, ETag middleware, idempotency middleware.
- Shared kernel: `MoneyRounding` service (explicit `MidpointRounding`) with a banned-API rule against parameterless `Math.Round`, decimal helpers (power, largest remainder), `DateOnly` utilities, Ethiopian calendar converter with unit tests.
- Architecture tests (layer rules).
- **Frontend monorepo** (now its own repository, [Sacco-UI](https://github.com/henask12/Sacco-UI)): pnpm workspaces + Turborepo, created with the shadcn CLI monorepo template; `apps/staff`, `apps/portal`, `packages/ui`, `packages/lib`, `packages/api-client`, `packages/config`; Tailwind v4 theme tokens, Ethiopic font, next-intl (`en`, `am`), Vitest, Storybook (Vite), Playwright; API client generation from OpenAPI.
- CI pipeline: restore, build, test (with PostgreSQL installed on the runner), lint, OpenAPI breaking-change check, client generation, frontend build.

Exit criteria:
- `dotnet test`, `pnpm build` and `pnpm test` pass in CI.
- Ethiopian ↔ Gregorian conversion passes the same table of known dates in C# and TypeScript (including Pagume and leap years).
- A sample tenant-owned entity is filtered by tenant in EF **and** blocked by RLS with the wrong `app.tenant_id`.
- Storybook shows `MoneyInput`, `EthDatePicker` and the theme in English and Amharic.

## Phase 1A — Own IAM

Specification: [15 IAM](15-iam.md) (ADR-021).

Deliverables:
- Threat model for the IAM.
- `Sacco.Iam` module on its own host name: discovery, JWKS, PAR, authorize, token (code, refresh, client credentials, token exchange), revocation, introspection, userinfo, RP-initiated and back-channel logout.
- Request validation per RFC 9700 / FAPI 2.0: PKCE S256, exact redirect URIs, `iss` in responses, `private_key_jwt`, DPoP, resource indicators; implicit and password grants rejected.
- Signing keys (ES256) encrypted at rest, rotation job, JWKS overlap, emergency rotation runbook.
- Authentication: passwords (PBKDF2, breached-password list), throttling and lockout, TOTP, passkeys for staff, recovery codes, staff invitations, activation codes, email reset, step-up.
- Sessions and devices, idle/absolute timeouts, revoke one/all, back-channel logout.
- Directory: platform users, tenants' staff users, OAuth clients (staff app, portal); member logins arrive in Phase 9.
- Access control: permission catalog, roles, amount limits, branch scope, SoD rules, maker-checker hooks, access review report.
- Token exchange for support access with tenant grants.
- `Sacco.Iam.Validation` for the API: JWT + DPoP validation, audience per surface, denylist check.
- IAM pages (login, MFA, activation, reset, security) in English and Amharic with tenant branding; BFF login (PAR + PKCE + private_key_jwt + DPoP) in both Next.js apps.
- Security events and audit.

Exit criteria:
- RFC test vectors (TOTP, PKCE, JWS) and all RFC 9700 attack tests pass.
- OpenID Foundation conformance suite: OpenID Connect Basic and Config OP profiles and FAPI 2.0 Security Profile OP tests pass against the test environment.
- Staff can log in to the staff app with password + TOTP or passkey; refresh token reuse revokes the session; step-up is enforced on a sample sensitive action.

## Phase 1 — Tenancy, master data core, ledger core, product engine framework

Deliverables:
- Platform area: create, suspend and list tenants; seed from template (CoA, roles, reference lists, holidays, sequences, product templates).
- Wire the API surfaces to the IAM from Phase 1A (scopes, audiences, permission policies); user and role management UI in the staff app.
- Tenant settings screen.
- Maker-checker framework (`change_requests`) and audit log interceptor.
- Reference lists, branches, employers, holidays UI.
- Chart of accounts, GL mapping UI.
- **Posting engine**, journal tables with balance constraint, append-only protection, idempotency keys, accounting periods.
- Effective-dated versioning framework (`IMasterDataResolver`, overlap exclusion constraint).
- **Product engine framework:** part contract, `IPartRegistry`, product templates, `product_version_parts`, JSON Schema publication, compatibility and GL completeness validation, `IProductSimulator` shell, condition builder and `IConditionEvaluator`, part feature flags; `SchemaForm` and `ConditionBuilder` components.
- Outbox table and dispatcher.
- Tenant isolation test suite (runs on every endpoint added from now on).

Exit criteria:
- Two tenants created; isolation suite green.
- A manual journal can be created, approved and posted; unbalanced journals are rejected by the database.
- A versioned record can be created, approved and superseded; the resolver returns the right version for any date.
- A dummy part with a settings schema appears in the product form **without any frontend change**, validates, and can be simulated.

## Phase 2 — Members, KYC, custom fields, shares

Deliverables:
- Member registration (individual first), duplicate detection, addresses, relations and beneficiaries, documents and photo/signature upload.
- Membership approval workflow and statuses.
- Custom member fields (definitions, values, usable in conditions).
- Share product master data; share purchase, transfer (if enabled), share statement.
- Registration fee via fee rules and posting engine.
- Member 360° view (profile, shares; other tabs fill in later phases).
- Portal access activation flag on the member (used in Phase 9).

Exit criteria:
- A member goes Applicant → Active after paying the registration fee and buying minimum shares; GL shows correct entries.

## Phase 3 — Savings parts and teller

Deliverables:
- Saving parts: ownership (individual, joint, minor), contribution (none, fixed, % salary, recurring plan, flexible target), withdrawal (all policies except rotation), return (daily/min/avg balance, fixed at opening, loyalty bonus), term (fixed, recurring, goal), loan link, penalties.
- Default saving templates (compulsory, voluntary, fixed, recurring, goal, child/youth, joint, women's group).
- Interest rate tables with versions, tiers and condition-based tiers.
- Automatic blocked account opening on activation; voluntary account opening.
- Deposits, withdrawals (all policy checks), transfers, holds, freezes, available-balance logic, joint signing rules.
- Contribution periods, arrears tracking, missed contribution penalty.
- Teller sessions, cash drawers, receipts (PDF), end-of-day count, over/short.
- Transaction approval above limits; reversal flow.
- Statements and passbook (Ethiopian and Gregorian dates) — generated by the API.

Exit criteria:
- Every default saving template is created **by configuration only** and its simulation matches the business rules.
- Blocked saving rejects withdrawal except per policy; voluntary withdrawal respects min balance and limits.
- Reversal restores balances and posts opposite entries; original remains.

## Phase 4 — Loan parts

Deliverables:
- Loan parts: borrower (individual, institutional), pricing (interest, fee-only), interest methods (flat, declining equal installment, declining equal principal, daily on outstanding), **schedule shapes** (regular, balloon, step, interest-only, bullet, seasonal, custom pattern, manual), frequencies (incl. custom months), disbursement (single, tranches, third party), eligibility rules (incl. condition rule), fees, penalties, allocation, special behaviours (salary advance, fast-track, top-up, reschedule).
- Default loan templates (development, emergency, school fees, salary advance, vehicle/asset, seasonal agricultural, balloon, step-up).
- Loan application, eligibility checklist, max-loan calculator, appraisal.
- Approval matrix routing (with condition-based routing), committee voting with quorum.
- Agreement and schedule PDF.
- Disbursement, repayments with allocation order, prepayment, early settlement, reschedule, top-up, write-off and recovery.

Exit criteria:
- Schedules for every shape match an independent spreadsheet to the cent for a test matrix (shapes × methods × terms × rates × grace), including the examples in [03 §3.3 and §10](03-business-rules.md#10-schedule-shapes).
- A seasonal and a balloon product are created by configuration only and work end to end.
- A full loan lifecycle posts correct journals; subledger reconciles to GL.

## Phase 5 — Guarantors, collateral, delinquency

Deliverables:
- Guarantor capture, capacity display, validation, consent.
- Pledges on disbursement (or approval), pro-rata or full-settlement release.
- Guarantor replacement, exit blocking.
- Default notification and recovery (borrower savings → guarantors pro-rata), receivables or guarantor loans.
- Own savings pledges, employer guarantee, insurance part.
- Collateral register, coverage checks, lien release.
- Days past due, buckets, PAR, provisioning calculation.

Exit criteria:
- The guarantor example in [03 Business Rules §4.3](03-business-rules.md#43-locking-and-release) reproduces exactly in an automated test.
- A member with active guarantees cannot complete exit.

## Phase 6 — Batch jobs, period close, year-end

Deliverables:
- Hangfire setup (PostgreSQL storage), per-tenant dispatcher, `job_runs` idempotency, job dashboard UI.
- Daily jobs: savings accrual, contribution arrears, loan penalties, delinquency, dormancy, hold expiry, standing instructions, maturities, recurring deposit checks, tranche reminders, reconciliation.
- Interest posting per product frequency (with WHT if configured), loyalty bonus.
- Month-end: provisioning, period soft and hard close.
- Year-end: close to surplus, surplus allocation proposal, dividend run.
- Business date and end-of-day process per tenant.

Exit criteria:
- Re-running any job for the same tenant and date posts nothing new.
- Interest posting matches the spreadsheet for a test portfolio, including a mid-month rate change.

## Phase 7 — Groups: Iqub and solidarity group loans

Deliverables:
- Group register (types, members, roles, status).
- Rotating parts (`CONTRIBUTION.ROTATING`, `WITHDRAWAL.ROTATION_PAYOUT_ONLY`, `TERM.ROTATION_CYCLE`): circles, rounds, payout order (fixed, lottery with recorded seed, bidding), fees, pledge/guarantor rule for paid members, late penalties, Iqub pool accounting.
- Group loan parts (`BORROWER.GROUP_JOINT_LIABILITY`, `SECURITY.GROUP_GUARANTEE`): sub-loans, group pledges, joint recovery, group-level collection and arrears blocking.
- Iqub and group loan templates.

Exit criteria:
- A 10-member Iqub runs a full cycle in tests; the pool is zero at the end and the payouts match [03 §11.1](03-business-rules.md#111-iqub-rotating-saving).
- A group loan default is recovered per [03 §11.2](03-business-rules.md#112-group-loans-with-joint-liability).
- Both are created by configuration only.

## Phase 8 — Interest-free parts

Deliverables:
- `PRICING.MURABAHA` (contract, asset, cost, markup, third-party payment), `PRICING.QARD_HASAN` (service fee), `RETURN.PROFIT_SHARE` (profit declaration and distribution), charity fund handling of late charges, separate GL mapping and reports.
- Templates for Murabaha, Qard Hasan and interest-free saving; enabled per tenant by feature flag.
- Review of contracts and flows with a Sharia advisor (see [09 Open Questions](09-open-questions.md)).

Exit criteria:
- No interest accrues on interest-free products; late charges post to the charity fund; contracts and statements show markup, not interest.

## Phase 9 — Member portal (view-only)

Deliverables:
- Member API (`/api/v1/me/...`): dashboard, accounts, transactions (cursor paging), statements (async PDF job), shares and dividends, loans and schedules, guarantees given/received, groups, notifications inbox, profile, sessions.
- Member logins in the IAM: branch-issued activation codes, password/PIN, optional TOTP or passkey, reset via branch or email, lockout, devices/sessions, portal security page (no SMS in Release 1).
- Portal app (`apps/portal`): mobile-first screens from [12 Member Portal §2](12-member-portal.md#2-release-1-scope-view-only), PWA install, tenant branding, `en`/`am`, both calendars.
- Member isolation test suite; mobile-readiness checklist ([13 §13](13-api-design.md#13-mobile-readiness-checklist-for-every-new-endpoint)) on every Member API endpoint.

Exit criteria:
- Portal acceptance criteria in [12 §7](12-member-portal.md#7-acceptance-criteria) pass.
- Every portal screen uses only documented Member API endpoints; the Member OpenAPI document passes the breaking-change check.

## Phase 10 — Payroll check-off, reporting, hardening, go-live

Deliverables:
- Employer deduction schedule export; remittance import, matching, mismatches, suspense, allocation priority.
- Reports listed in [01 Requirements §3.12](01-requirements.md#312-reporting-rpt), PDF and Excel, both calendars.
- Regulatory / general assembly report formats (after confirming with the cooperative authority).
- Security review: OWASP ASVS 5.0 checklist, OpenID conformance re-run, **external penetration test** of IAM, APIs and portal; performance test with a realistic data volume; backup and restore drill.
- Data migration tooling: Excel templates for members, opening balances, active loans with schedules, guarantors, groups; validation report; dry runs.
- Deployment scripts for **both** Windows Server (IIS) and Linux (systemd + Nginx) at the Ethiopian hosting company (API + two Next.js apps, wildcard DNS/TLS for portal subdomains); runbook; user manuals (EN/AM) for staff and members; training.
- UAT with the first SACCO customer (no pilot yet): confirm the defaults in [09 Open Questions](09-open-questions.md), configure their products, parallel run for at least one month-end.

Exit criteria:
- First SACCO customer signs off UAT; parallel run balances match their old system or spreadsheet.
- Restore from backup tested successfully.

## Phase 11 — Release 2 (outline)

Member mobile app in **Flutter** on the Member API, built when SACCO customers ask for it (ADR-019), field-officer app on the Staff API, portal self-service (loan application, guarantor consent, change requests), payments (Telebirr, CBE Birr, M-Pesa Ethiopia), SMS (alerts and OTP) and push notifications through the outbox, USSD, bank integrations, Fayda verification, revolving credit lines, microinsurance, governance module, investment module (if the new proclamation applies).

---

## Testing strategy

| Level | What | Tooling |
|---|---|---|
| Domain unit tests | Every formula in [03 Business Rules](03-business-rules.md), with the worked examples as fixed test cases; property tests for every schedule shape (balance ends at 0, Σ principal = P) | xUnit, FsCheck (optional) |
| Part tests | Each part: settings validation, compatibility rules, behaviour, simulator scenario | xUnit |
| Application tests | Use cases against a real PostgreSQL test database, data reset per test | xUnit, Respawn |
| Isolation tests | Tenant A cannot see tenant B; member A cannot see member B | xUnit, WebApplicationFactory |
| API contract | OpenAPI breaking-change check per surface; generated clients compile | oasdiff (or similar) |
| Frontend | `packages/lib` (money, calendar) and `packages/ui` components; schema-driven forms; end-to-end flows in staff app and portal | Vitest, Testing Library, Storybook, Playwright |
| Reconciliation | Subledger = GL after every test scenario | custom assertions |
| Performance | Month-end jobs on 100k accounts; portal home on a throttled 3G profile | k6 or custom harness, Lighthouse |

## Working with Claude on this project

1. Move `claude-skills/` to `.claude/skills/` (see README), install the external frontend skills, then open the repository root in Claude Code so `CLAUDE.md` and the skills load.
2. Work one phase at a time. Start a session with, for example: *"Read docs/06-implementation-plan.md Phase 4 and the related requirement IDs. Propose the task breakdown before writing code."*
3. Ask for tests first on any calculation: *"Write failing tests for the BALLOON schedule part using docs/03-business-rules.md §10.1, then implement it."*
4. New product needs: first check whether templates and parts already cover it (configuration). Only if not, follow the `product-engine` skill to add a part.
5. Keep docs as the source of truth: when a rule changes, update `docs/` in the same pull request. Record new decisions in [08 Decisions](08-decisions.md) and resolved questions in [09 Open Questions](09-open-questions.md).

## Main risks

| Risk | Mitigation |
|---|---|
| Rules differ widely between SACCOs; no pilot yet | Product engine with parts, templates and conditions; defaults from published SACCO rules; confirm with the first customer |
| Product engine becomes too abstract or slow to build | Fixed slots, typed part interfaces, only the parts in the catalog; simulator and tests for every part |
| Regulatory change (new cooperatives proclamation, ECC directives) | Keep rules parameterised; review [07 Ethiopia Context](07-ethiopia-context.md) each phase |
| Own IAM is large and security-critical | Separate phase (1A), RFC 9700 attack tests, test vectors, OpenID conformance suite, ASVS review, external pen test, no custom cryptography |
| Cross-tenant or cross-member data leak | Query filters + RLS + token-only identity + isolation test suites + review checklist |
| Calculation errors | Decimal only; spreadsheet-verified test cases; reconciliation job |
| Mobile app later needs backend changes | API-first rules and mobile-readiness checklist from Phase 0; portal uses only the Member API |
| Poor connectivity at branches and for members | Lightweight UI, cursor paging, ETags, compression, idempotent retries |
| Data migration quality | Templates, validation reports, multiple dry runs, parallel run |
| One developer: capacity and single point of knowledge | Strict phase order, Claude Code for volume, docs and ADRs kept current, automated checks as reviewer, optional earlier go-live |
| No Docker → environment drift | Scripted setup, pinned versions (`global.json`, `.nvmrc`, `packageManager`), same PostgreSQL major version everywhere |
