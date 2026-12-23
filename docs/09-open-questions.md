# 09 — Open Questions

Answer these before or during the phase shown. When a question is answered, record the answer and date, and update the affected docs (and [08 Decisions](08-decisions.md) if it is a design decision).

**No pilot SACCO yet (Q1).** Questions that would have gone to pilots are **not blocking**: every one of them is a configurable setting. Each has a default below, built from published SACCO rules, to be confirmed with the first SACCO customer.

## Answered

| # | Question | Answer (2026-11-29) | Effect |
|---|---|---|---|
| Q1 | Pilot SACCOs and their bylaws? | **None yet.** | Defaults from public examples; UAT with the first customer ([06 Plan](06-implementation-plan.md)) |
| Q5 | Interest-free products in Release 1? | **Yes**, Phase 8, behind a per-tenant feature flag. | — |
| Q14 | SACCO unions as tenants that lend to member SACCOs? | **No.** | Out of scope ([01 §1.3](01-requirements.md#13-out-of-scope)) |
| Q15 | Hosting? | **An Ethiopian hosting company**, data and backups in Ethiopia. | ADR-017 |
| Q16 | Windows or Linux in production? | **Both supported.** | Deployment scripts and docs for both (ADR-017) |
| Q18 | SMS? | **Not in Release 1.** | No SMS alerts or SMS OTP; portal inbox and printed letters instead; `ISmsSender` interface kept for later (ADR-018) |
| Q21 | Team? | **One full-stack developer** (working with Claude Code). | Plan adjusted ([06 Plan](06-implementation-plan.md#delivery-with-one-full-stack-developer)) |
| Q25 | Portal login? | Follows from Q18 and Q26: activation code issued at the branch, password (or PIN per tenant), optional authenticator app; reset at the branch or by email. | [12 Member Portal §4](12-member-portal.md#4-access-and-login) |
| Q26 | Portal URL? | **Subdomain per SACCO** (`{sacco}.<portal-domain>`). | Wildcard DNS and TLS certificate (ADR-016) |
| Q27 | Mobile app? | **Flutter, later** — built when SACCO customers ask for it. | ADR-019; Member API stays mobile-ready |
| Q19 | Commercial model? | **One-off licence / set-up fee, or not decided yet.** No billing features in Release 1; invoicing happens outside the system. | ADR-020; usage per tenant is already tracked, so billing can be added later |
| Q28 | shadcn primitives and branding? | **Base UI**; SACCOs **can** set their own logo and primary colour. | ADR-015, [14 Frontend](https://github.com/henask12/Sacco-UI/blob/main/docs/14-frontend.md) |

## Still open — regulator, lawyer, auditor, tax adviser

| # | Question | Needed by | Who | Answer |
|---|---|---|---|---|
| Q2 | Does the new cooperatives proclamation (reported October 2026) replace Proclamation 985/2016? Which savings, loan, reserve or reporting rules change? | Phase 1 | ECC / lawyer | |
| Q3 | Official text and number of the ECC financial cooperatives directive: exact definition of the 80% loanable savings cap and other ratios. | Phase 3 | ECC | |
| Q4 | Required regulatory and general assembly report formats (federal ECC vs regional bureau). | Phase 10 | ECC / regional bureau | |
| Q6 | Is withholding tax applied to members' savings interest and dividends? At what rates? | Phase 3 | Tax adviser | |
| Q7 | Legal maximum salary deduction for loan repayment, and does compulsory saving count toward it? | Phase 4 | Lawyer / employers | |
| Q8 | Statutory reserve percentage and other mandatory fund allocations at year-end. | Phase 6 | Proclamation / auditor | |
| Q9 | Provisioning buckets and percentages SACCOs must use. | Phase 5 | Auditor / ECC | |
| Q17 | Personal data protection obligations (consent wording, retention periods, breach notification). | Phase 2 | Lawyer | |
| Q24b | Who reviews the interest-free products (Sharia advisor) before any SACCO enables them? | Phase 8 | Project owner | |
| Q30 | Rounding rule for money: half-up (ties away from zero) or banker's rounding, and where residues go — confirm with the auditor. | Phase 3 | Auditor | |

## Not blocking — configurable, default chosen, confirm with the first SACCO customer

| # | Question | Default used until confirmed |
|---|---|---|
| Q10 | Blocked saving partial release | `ON_EXIT_ONLY`; partial release available as a setting |
| Q11 | Guarantor lock release and recovery order | Pro-rata release; recovery: borrower's pledged savings → borrower's other savings → guarantors pro-rata |
| Q12 | Schedule calendar and Pagume | Ethiopian month, due day 30, Pagume skipped |
| Q13 | Group and institutional members | Individual members; groups via the group register; institutional members optional (setting) |
| Q20 | Data migration scope | Excel templates for members, opening balances, active loans with schedules, guarantors; 1 year of history (adjust per customer) |
| Q22 | Iqub rules | All three payout methods available; default lottery with recorded seed; fee 0%; paid members must have a guarantor or pledge |
| Q23 | Group loan rules | 5–10 members; 10% group pledge; recovery own pledge → others pro-rata; no new loans while any member is in arrears |
| Q24a | Which SACCOs need interest-free products | Parts built in Phase 8, disabled by default; enabled per tenant on request |
| Q29 | Seasonal loans | Payment months chosen per product; interest in non-payment months capitalized |
