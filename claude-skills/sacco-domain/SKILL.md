---
name: sacco-domain
description: SACCO business rules for this project — blocked, voluntary and other savings, contributions and arrears, shares, loans, eligibility, schedules and schedule shapes, penalties, guarantors, collateral, Iqub rotating savings, group loans, interest-free products, exit, dividends. Use before writing or reviewing any domain logic or tests in Savings, Loans, Guarantees, Groups, Shares or Members.
---

# SACCO domain rules

The authoritative rules and formulas are in `docs/03-business-rules.md`; parameters are in `docs/02-master-data.md`; how products are composed from parts is in `docs/11-product-engine.md` (see the `product-engine` skill). This skill is the checklist for applying the rules. Read the relevant section of those docs before coding.

All behaviour comes from the product's composed parts — never branch on product codes or template names.

## Core concepts

- **Member** owns: share account(s), one blocked saving account per compulsory product, optional voluntary/fixed/goal accounts, loans, guarantees given.
- **Blocked (compulsory) saving:** regular required contribution; withdrawal only per `WithdrawalPolicy` (usually exit only); can be pledged for own loan and as guarantee; counts toward loan eligibility.
- **Voluntary saving:** free deposits; withdrawals limited by min balance, limits, notice and fees.
- **Available balance** = ledger − holds − pledges − min balance. Always check available, never ledger, for withdrawals and pledges.

## Rules to apply every time

1. Load parameters from the **product version effective on the business date** (`IMasterDataResolver`). Never hard-code a value.
2. Each eligibility check returns a structured result (`RuleCode`, `Passed`, `Expected`, `Actual`) so the UI can show a checklist. Do not throw on the first failure; evaluate all.
3. Max loan = min(product max, by savings, by capacity, by cover); return the binding constraint.
4. Schedules: declining equal installment is the default; last installment absorbs rounding; Σ principal = P exactly; final balance = 0.
5. Repayment allocation follows the product's ordered list (default Penalty → Fees → Interest → Principal), oldest installment first.
6. Penalties never compound (no penalty on penalty) and respect grace days and caps.
7. Contributions apply to the oldest unpaid period first.
8. Interest-free products (Murabaha, Qard Hasan, profit share) are separate pricing types: no time-based interest, late charges go to the charity fund account. Do not reuse interest code paths for them.
9. Schedule shapes (balloon, step, interest-only, bullet, seasonal, custom pattern, manual, tranches) follow `docs/03-business-rules.md §10`; every shape ends at a zero balance with Σ principal = P.
10. Joint accounts enforce the signing rule; minor accounts require the guardian until conversion age.

## Groups (Iqub and group loans)

- Iqub: pot = members × contribution; payout = pot − fee (− bid discount for bidding); payout order recorded (lottery seed stored); paid members keep contributing; the Iqub pool account must be zero at cycle end (`docs/03-business-rules.md §11.1`).
- Group loans: individual sub-loans; group pledge per member; default recovery = own pledge → other members' group pledges pro-rata, capped, largest remainder; optional block on new loans while any member is in arrears (`§11.2`).

## Guarantors

- `RequiredCover = LoanAmount × RequiredCoverPercent − OwnPledgedSavings` (if own savings count).
- `Capacity = EligibleSavings × CapacityFactor − CurrentExposure − OwnLoanPledge`.
- Validate: active, membership months, no arrears, max loans guaranteed, not borrower, spouse and employer rules, consent recorded.
- Lock via a `Pledge` hold on the guarantor's blocked saving at `LockTiming`.
- Release pro-rata to principal repaid or on full settlement (`ReleaseMethod`). Recalculate after every repayment and reversal.
- Default recovery order: borrower pledged savings → borrower other savings (if allowed) → guarantors pro-rata to current lock, capped, largest remainder split.
- A member with active guarantees cannot complete exit; replacement places the new pledge before releasing the old.

## Lifecycle states (do not invent others)

- Member: Applicant, Active, Dormant, Suspended, Deceased, ExitInProgress, Exited.
- Saving account: Pending, Active, Dormant, Frozen, Closed.
- Loan: Draft, Submitted, UnderAppraisal, PendingApproval, Approved, Rejected, Active, InArrears, Restructured, Closed, WrittenOff.
- Guarantor: Pending, Accepted, Declined → Active, Released, Replaced, Invoked.
- Group: Forming, Active, Suspended, Closed. Rotation cycle: Planned, Running, Completed, Cancelled. Rotation round: Open, Collected, PaidOut.

Model transitions explicitly (a method per transition that checks the current state) and record history.

## Testing

- Every worked example in `docs/03-business-rules.md` is a fixed test case — keep them passing.
- Add property tests for schedules (balance reaches zero, totals add up) across methods, terms and rates.
- Test boundaries: exactly at limits, one cent over, grace day edge, rate change mid-period, Pagume periods, leap years.
- Compare against an independent spreadsheet for new calculation types and keep the spreadsheet values in the test.

## When the rule is unclear

Do not guess a policy. Add a parameter with a safe default (most restrictive), document it in `docs/02-master-data.md`, and add the question to `docs/09-open-questions.md`.
