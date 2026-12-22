---
name: money-and-ledger
description: Rules for money in this project — decimal types, rounding, splitting amounts, the posting engine, double-entry journals, GL mapping, reversals, idempotency and balance concurrency. Use whenever code changes a balance, posts a transaction, computes interest, fees or penalties, or rounds an amount.
---

# Money and ledger

See `docs/03-business-rules.md §1`, `docs/04-architecture.md §5` and ADR-005/006.

## Types

| Where | Type |
|---|---|
| C# | `decimal` only. Never `double`/`float`. Literals with `m` suffix: `0.13m`. |
| PostgreSQL | amounts `numeric(18,2)`, accruals `numeric(18,6)`, rates `numeric(9,6)` (fraction: 0.13 = 13%) |
| EF Core | configure precision explicitly: `.HasPrecision(18, 2)` etc. |
| JSON | strings: `"amount": "1250.00"`, `"rate": "0.130000"` (custom `JsonConverter<decimal>`) |
| TypeScript | string or `decimal.js`; never `number` arithmetic on money |

Use a `Money` helper (amount + currency is optional in Release 1 since everything is ETB) with `Round(RoundingMode)` and `Allocate(parts)`.

## Rounding

- Round only at: installment amounts, interest posting, fee and penalty amounts, allocation results.
- **One owner:** all money rounding goes through the `MoneyRounding` service, using the tenant's `RoundingMode`: `MidpointRounding.AwayFromZero` for `HalfUp`, `MidpointRounding.ToEven` for `HalfEven`.
- Never call `Math.Round(decimal)` without a `MidpointRounding` argument — it defaults to banker's rounding, while PostgreSQL rounds ties away from zero. A banned-API analyzer enforces this.
- Never round money in SQL (`round()`), and never let PostgreSQL round silently: the posting engine rejects amounts with more than 2 decimals before saving.
- Residues from splits or conversions post to the rounding-residue GL account, never disappear.
- Keep daily accruals to 6 decimals and round the period total when posting — never sum rounded daily amounts.
- Powers: use `DecimalMath.Pow(decimal x, int n)` (repeated multiplication / exponentiation by squaring). Do not use `Math.Pow`.

## Splitting an amount (largest remainder)

To split `Total` by weights (guarantors, beneficiaries, members):
1. Raw share = Total × weight / Σweights.
2. Floor each to 2 decimals.
3. Distribute the remaining cents one by one to the parts with the largest fractional remainders (tie-break by stable order, e.g. ID).
4. Assert Σ parts = Total.

## Posting engine

- `IPostingEngine.Post(PostingRequest)` is the **only** way to create journal entries and change balances.
- A `PostingRequest` contains: tenant business date, value date, source (type + id), event code, idempotency key, legs (product/account references and amounts). The engine resolves GL accounts from `gl_mappings` and fails if any mapping is missing.
- In one database transaction it:
  1. Checks the idempotency key (returns the existing result if present).
  2. Checks the accounting period is open for the business date.
  3. Locks affected balance rows (`SELECT … FOR UPDATE`, in a consistent order by ID to avoid deadlocks).
  4. Validates business constraints (available balance, no negative balance unless allowed).
  5. Writes `journal_entries` + `journal_lines` (Σ debit = Σ credit, enforced again by DB trigger).
  6. Writes subledger rows (`saving_transactions`, `loan_transactions`, …) and updates balance tables.
  7. Writes the audit entry.
- Never update `saving_balances` or `loan_balances` outside the engine.

## Reversals

- `Reverse(entryId, reason)` posts a new entry with every line's debit and credit swapped, `reversal_of_id` set, and re-applies dependent effects (installment payments, holds, guarantor locks, arrears).
- A reversal needs approval (approval matrix) and cannot target an entry in a hard-closed period — post an adjustment in the current period instead.
- An entry can be reversed only once.

## GL mapping events (naming)

Use stable event codes, e.g. `SAV_DEPOSIT_CASH`, `SAV_WITHDRAW_CASH`, `SAV_INTEREST_POST`, `SAV_WHT`, `LN_DISBURSE_TO_ACCOUNT`, `LN_REPAY_PRINCIPAL`, `LN_REPAY_INTEREST`, `LN_PENALTY_CHARGE`, `LN_FEE_CHARGE`, `LN_PROVISION`, `LN_WRITEOFF`, `GRT_RECOVERY`, `SHR_BUY`, `SHR_REFUND`, `DIV_DECLARE`, `DIV_PAY`, `FEE_REGISTRATION`, `TLR_OVER_SHORT`, `SUSPENSE_IN`, `SUSPENSE_OUT`. Add new codes to the tenant CoA template seed and to `docs/02-master-data.md §12`.

## Tests

- Every posting test asserts: entry balances, subledger balance = Σ subledger transactions, GL control account = Σ subledger.
- Concurrency test: two parallel withdrawals on the same account cannot overdraw it.
- Idempotency test: same key twice → one entry.
- Reversal test: balances return to the original; original entry untouched.
