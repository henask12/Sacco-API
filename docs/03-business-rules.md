# 03 — Business Rules and Calculations

**Status:** Draft v0.1 (2026-11-29)
**Related:** [01 Requirements](01-requirements.md) · [02 Master Data](02-master-data.md) · [11 Product Engine](11-product-engine.md)

Every rule here takes its parameters from master data. Names in `CodeStyle` refer to parameters in [02 Master Data](02-master-data.md). Worked examples use illustrative values, not any SACCO's actual policy.

---

## 1. Money, rates and rounding

| Rule | Detail |
|---|---|
| Type | `decimal` in C#, `numeric` in PostgreSQL, string or decimal library (never JS `number`) in the frontend. |
| Amount precision | `numeric(18,2)` for balances and transaction amounts. |
| Accrual precision | `numeric(18,6)` for daily accruals; rounded only when posted. |
| Rate storage | Fraction, `numeric(9,6)`: 0.070000 = 7% per year. |
| Rounding | One owner: the `MoneyRounding` service, using the tenant `RoundingMode` (`HalfUp` = `MidpointRounding.AwayFromZero`, default; `HalfEven` = `ToEven`), applied only at defined points: installment amounts, posted interest, fees, penalties, allocations. Never `Math.Round` without a mode (C# defaults to banker's rounding, while PostgreSQL rounds ties away from zero). Never round money in SQL. The posting engine rejects amounts with more than 2 decimals. Residues post to a rounding-residue GL account. The rule is to be confirmed with the auditor (Q30). |
| Allocation remainders | When splitting an amount across parties (guarantors, members, installments), use the **largest remainder** method so the parts always add up exactly to the total. |
| Powers | C# has no `Math.Pow` for `decimal`. Use a tested decimal helper (repeated multiplication for integer exponents). Never convert to `double`. |

## 2. Savings

### 2.1 Balances

```
LedgerBalance    = Σ posted credits − Σ posted debits
AvailableBalance = LedgerBalance − ManualHolds − PledgedAmount − MinBalance
```

Withdrawal is allowed only if `Amount ≤ AvailableBalance` and the product's `WithdrawalPolicy` allows it.

### 2.2 Blocked (compulsory) saving: contributions and arrears

- Expected contribution per period = `DefaultContributionAmount`, or `ContributionPercent × salary`, or the member's approved custom amount.
- Received contributions are applied to the **oldest unpaid period first**.
- A period is **in arrears** when, `ArrearsGraceDays` after its due date, received < expected.
- `MonthsInArrears` = number of periods in arrears.
- If `MonthsInArrears ≥ MonthsInArrearsToBlockLoan`, new loan applications fail eligibility.
- Missed contribution penalty is charged once per period in arrears (per the penalty rule), never compounded.
- Overpayment: credit the excess to the blocked account as advance contributions (default), or to voluntary saving (configurable).

### 2.3 Blocked saving: withdrawal

| `WithdrawalPolicy` | Behaviour |
|---|---|
| `NotAllowed` / `OnExitOnly` | Withdrawal only through member exit settlement. |
| `PartialRelease` + `AboveMinimum` | Can withdraw the part above `MinBalance` and above pledged amounts. |
| `PartialRelease` + `PercentPerYear` | Up to `PartialReleaseValue`% of the balance per fiscal year. |
| `PartialRelease` + `AfterYears` | Allowed only after N years of membership. |

Partial releases follow `PartialReleaseRequiresApproval`.

### 2.4 Interest on savings

Daily accrual (default):

```
DailyAccrual = EODBalance × AnnualRate / DaysInYear       (kept to 6 dp)
```

- `EODBalance` = end-of-day balance, set to 0 if below `MinBalanceForInterest`.
- `DaysInYear` from `DayCountBasis` (365 for `Actual/365`, 360 for `Actual/360`).
- The rate is the version effective **on that day**. A mid-month rate change splits the month automatically.
- Tiered rates: `Tiered by band` applies each band's rate to the portion in that band (default); `Whole balance` applies one rate to the full balance (option).

Alternative bases:
- `MinimumMonthlyBalance`: lowest EOD balance in the month × rate × days in period / DaysInYear.
- `AverageMonthlyBalance`: average EOD balance × rate × days in period / DaysInYear.

Posting (per `PostingFrequency`):

```
GrossInterest  = round( Σ DailyAccrual over the period )
WithholdingTax = round( GrossInterest × WHT rate )      (if configured)
NetInterest    = GrossInterest − WithholdingTax
```

Journal: Dr Interest expense (gross) / Cr Member savings (net) / Cr WHT payable.

**Example.** Balance 10,000.00 ETB held for 30 days at 7%, Actual/365:
10,000 × 0.07 × 30 / 365 = 57.534246… → posted **57.53**.

### 2.5 Dormancy

- `LastActivityDate` = date of the last **member-initiated** transaction (system postings such as interest do not count).
- When `BusinessDate − LastActivityDate > DormancyDays`, the account becomes Dormant: withdrawals need approval, and interest continues unless configured otherwise.
- Reactivation: on a member-initiated transaction with KYC re-check, as configured.

## 3. Loans

### 3.1 Eligibility checks (all must pass)

1. Member status is Active.
2. Membership age ≥ `MinMembershipMonths`.
3. Consecutive contribution months ≥ `MinConsecutiveContributionMonths`.
4. Contribution arrears ≤ `MaxContributionArrearsMonths`.
5. Active loans < `MaxActiveLoansOfThisProduct` and `MaxActiveLoansTotal`.
6. No arrears on other loans (if `RequiresNoOtherArrears`).
7. Age at maturity ≤ `MaxAgeAtMaturity`.
8. Requested amount and term within product limits.
9. Requested amount ≤ maximum loan (§3.2).
10. Guarantor and collateral requirements met (§4, §5).

The application screen shows each check as pass or fail with the actual values.

### 3.2 Maximum loan

```
EligibleSavings = Σ over counted products ( Balance × EligibilityWeight ) − amounts already pledged

MaxBySavings =
    Multiplier rule: EligibleSavings × SavingsMultiplier − OutstandingLoansCountedAgainstSavings
    Ratio rule:      EligibleSavings / RequiredSavingsRatio − OutstandingLoansCountedAgainstSavings

MaxInstallment = NetSalary × MaxDeductionPercentOfNetSalary − ExistingMonthlyDeductions
MaxByCapacity  = present value of MaxInstallment over the term at the product rate

MaxByCover     = OwnPledgeableSavings + Σ guarantor capacities + Σ collateral value after haircut
                 (only when guarantors or collateral are required)

MaxLoan = min( MaxAmount, MaxBySavings, MaxByCapacity, MaxByCover )
```

The calculator returns `MaxLoan` and which constraint was binding.

**Example (capacity).** Net salary 12,000; max deduction 33% = 3,960; existing deductions 500 (contribution) + 1,500 (other loan) = 2,000; `MaxInstallment` = 1,960. At 13% declining over 36 months, `MaxByCapacity` ≈ **58,170.68**.

> Whether the compulsory contribution counts as an "existing deduction" is configurable. Confirm the salary deduction cap against the Labour Proclamation No. 1156/2019 and each employer's policy.

### 3.3 Repayment schedules

Let `P` = principal, `n` = number of installments, `r` = periodic rate = annual rate / periods per year (12 for monthly).

**Declining balance, equal installments (annuity)** — default

```
Installment = P × r × (1+r)^n / ((1+r)^n − 1)
Interest_k  = round( OpeningBalance_k × r )
Principal_k = Installment − Interest_k
Last installment absorbs the rounding difference so the balance is exactly 0.
```

Example: P = 100,000; 13% per year; 12 months → r = 0.0108333…

| # | Interest | Principal | Installment | Balance |
|---|---|---|---|---|
| 1 | 1,083.33 | 7,848.40 | 8,931.73 | 92,151.60 |
| 2 | 998.31 | 7,933.42 | 8,931.73 | 84,218.18 |
| … | | | | |
| 12 | 95.72 | 8,835.97 | 8,931.69 | 0.00 |

Total interest: 7,180.72.

**Declining balance, equal principal**

```
Principal_k = P / n (rounded; remainder on last)
Interest_k  = OpeningBalance_k × r
```

**Flat**

```
TotalInterest = P × AnnualRate × TermMonths / 12
Installment   = (P + TotalInterest) / n
```

Same example: total interest 13,000; installment 9,416.67. A flat rate costs the member much more than the same declining rate (here close to double in effective terms), so the agreement must show total cost of credit for both methods.

**Grace periods**
- `PrincipalOnly`: only interest is due during grace.
- `PrincipalAndInterest`: nothing due; interest is charged, capitalized or waived per `InterestDuringGrace`.

**Day-based interest option** (`DailyOnOutstanding`): interest for each period = outstanding × annual rate × actual days / DaysInYear. Use for irregular repayments and early settlement.

### 3.4 Repayment allocation

Default order: **Penalty → Fees → Interest → Principal**, oldest installment first.

- Overpayment beyond the current due: per member instruction, either prepay principal (reduce term, default) or reduce installment, or hold as advance for next installments.
- Early full settlement: outstanding principal + interest accrued to date (not the full scheduled interest, unless a flat product says otherwise) + any `EarlySettlementFee`.

### 3.5 Penalty on overdue installments

```
DaysOverdue = BusinessDate − DueDate − PenaltyGraceDays      (if > 0)
Penalty     = OverdueBase × OverduePenaltyRate × DaysOverdue / 30
```

`OverdueBase` = overdue principal or overdue installment (`OverduePenaltyType`). Penalty is capped by `PenaltyCap` and never charged on penalty.

Example: installment 8,931.73 overdue 25 days, grace 5 → 20 chargeable days at 2% per month → 8,931.73 × 0.02 × 20/30 = **119.09**.

### 3.6 Delinquency and provisioning

- `DaysPastDue` = days since the oldest unpaid installment's due date.
- Bucket = per the delinquency profile; recalculated daily.
- **PAR30** = outstanding principal of loans with DPD > 30 / total outstanding principal.
- Provision required = Σ outstanding principal × bucket %. Month-end posts the change in provision (Dr Provision expense / Cr Loan loss reserve).

### 3.7 Rescheduling, top-up, write-off

- Reschedule: new schedule from the outstanding balance; the old schedule is archived, not deleted; counts toward `MaxReschedules`; may reset delinquency only if policy allows.
- Top-up: new loan whose disbursement first settles the old loan; requires `TopUpMinPercentRepaid`; full eligibility re-run.
- Write-off: approved; Dr Loan loss reserve / Cr Loan portfolio; loan moves to off-balance-sheet tracking; later recoveries credit recovery income.

## 4. Guarantors

### 4.1 Required cover

```
RequiredCover = LoanAmount × RequiredCoverPercent − OwnPledgedSavings   (if OwnSavingsCountAsCover)
```

Guarantors are needed when `RequiredCover > 0` and the product's `GuarantorsRequired` rule applies.

### 4.2 Guarantor capacity

```
GuarantorCapacity = EligibleSavings(capacity products) × GuarantorCapacityFactor
                    − CurrentGuaranteeExposure
                    − OwnLoanPledge          (if the guarantor has their own loan)
```

Checks: capacity ≥ amount being guaranteed; number of loans already guaranteed < `MaxLoansGuaranteedPerMember`; membership months; no arrears; not the borrower (self-cover goes through own pledge); spouse rule; same-employer rule.

Acceptance rule: `Σ GuaranteedAmount ≥ RequiredCover`, with guarantor count between `MinGuarantors` and `MaxGuarantors`.

### 4.3 Locking and release

- At `LockTiming`, a pledge is placed on each guarantor's blocked saving for their `GuaranteedAmount`.
- `ProRataToPrincipalRepaid`:

```
CurrentLock_g = GuaranteedAmount_g × OutstandingPrincipal / OriginalPrincipal
```

  Recalculated after each repayment; the released difference becomes available.
- `OnFullSettlement`: the full lock stays until the loan is closed.
- Rescheduling or top-up requires guarantor re-consent if their exposure or the term increases.

**Example.** Loan 120,000. Borrower pledges own blocked saving 30,000; required cover 100% → 90,000 from guarantors. A guarantees 45,000 (capacity 50,000), B guarantees 45,000 (capacity 60,000). After 40,000 principal is repaid (outstanding 80,000 = ⅔), with pro-rata release: borrower pledge 20,000, A 30,000, B 30,000.

### 4.4 Default and recovery

1. DPD ≥ `DefaultDaysToNotifyGuarantors` → portal inbox message and printed letter to all guarantors (SMS later).
2. DPD ≥ `DefaultDaysToRecoverFromGuarantors` → with approval, recover the overdue amount (or the full outstanding if the loan is accelerated):
   1. From the borrower's pledged savings.
   2. From the borrower's other savings (if policy allows).
   3. From guarantors, pro-rata to their current lock, each capped at their lock, split with the largest remainder method.
3. Each guarantor recovery creates a receivable from the borrower (`ReceivableFromBorrower`) or a new loan to the guarantor (`ConvertToGuarantorLoan`).
4. If the borrower later pays, receivables are repaid to guarantors first (configurable).

### 4.5 Guarantor exit or replacement

- A member with active guarantees cannot complete exit until each guarantee is replaced or the loan is settled.
- Replacement: new guarantor passes all checks and consents; the new pledge is placed before the old one is released.

## 5. Collateral

```
CollateralValue = Σ ( ValuationAmount × (1 − Haircut) )     for valid, unexpired valuations
Coverage        = CollateralValue / LoanAmount  ≥ RequiredCoverageRatio
```

Liens are released only after loan closure and approval.

## 6. Calendar and dates

- **Storage:** all dates stored as Gregorian `date` (`DateOnly`) and timestamps as UTC `timestamptz`. Ethiopian dates are a **display and input format** only.
- **Ethiopian calendar:** 12 months of 30 days, plus Pagume of 5 days (6 in an Ethiopian leap year). The year starts on Meskerem 1 (11 September, or 12 September in the year before a Gregorian leap year).
- **Monthly schedules** with `ScheduleCalendar = Ethiopian`: due on day `N` of each Ethiopian month. Because every regular month has 30 days, day 30 always exists. With `PagumeRule = SkipPagume`, Pagume never holds a due date; the period from Nehase to Meskerem is still one monthly period.
- **Monthly schedules** with `ScheduleCalendar = Gregorian`: due day 29–31 falls back to the last day of shorter months.
- **Interest accrual** always counts actual days between Gregorian dates.
- **Holidays and non-working days:** due dates shift per `HolidayShiftRule`; no penalty accrues for a shifted day.
- **Fiscal year:** per `FiscalYearStart` (default Hamle 1). Period close and dividends follow it.
- **Business date:** each tenant has its own business date; all postings use it, not the server clock.

## 7. Shares, exit and year-end

### 7.1 Member exit settlement

```
Credits = Blocked savings + Voluntary savings + Shares at refund value
        + Accrued interest (if paid on exit) + Declared unpaid dividends
Debits  = Outstanding loan principal + Interest to date + Penalties + Exit fees
Settlement = Credits − Debits
```

- Guarantees given must be zero (replaced or settled) first.
- Positive settlement → paid after `ExitPayoutNoticeDays`.
- Negative settlement → member pays, or recovery from guarantors applies.

### 7.2 Year-end surplus allocation (proposal for general assembly approval)

```
NetSurplus
 → Statutory reserve      (StatutoryReserveRate, per proclamation and bylaws)
 → Other funds            (education, social, development — per bylaws)
 → Dividend on shares     (rate approved by the general assembly)
 → Patronage refund       (optional: in proportion to interest paid or savings held)
```

The system calculates a proposal; posting happens only after the approved figures are entered.

### 7.3 Dividend per member

`YearEndBalance` basis: `Dividend = SharesAtYearEnd × ParValue × DividendRate`.
`WeightedAverageMonthly` basis: `Dividend = Σ (month-end share capital) / 12 × DividendRate`.
Withholding tax applied if configured; paid to an account or as cash.

## 8. Interest-free products (later release, to confirm with a Sharia advisor)

| Product | Rule outline |
|---|---|
| Murabaha (cost-plus) | SACCO buys an asset and sells it to the member at cost + an agreed markup, fixed at contract. Installments repay a fixed total; no extra profit for late payment. |
| Qard Hasan | Benevolent loan; principal only; a fixed service fee for actual costs only. |
| Profit-sharing saving | No fixed rate; members share actual profits by an agreed ratio. Posted after profits are known. |
| Late payment | Any late charge goes to a charity fund account, **not** to income. |

These need their own GL mapping, contracts and reports, and must not reuse interest-based calculations.

## 9. Transactions and reversals

- Every posting has an idempotency key; a duplicate request returns the original result.
- A reversal posts the exact opposite entries, links to the original, and re-runs dependent effects (for example re-evaluates arrears, guarantor locks and penalties).
- No posting into a hard-closed period. Back-dating within open periods needs the `transactions.backdate` permission and triggers recalculation of interest accruals from that date.

## 10. Schedule shapes

These are the loan `ScheduleShape` parts from [11 Product Engine §4](11-product-engine.md#4-loan-parts-catalog). Symbols as in §3.3. All shapes end with a balance of exactly 0; the last installment absorbs rounding.

### 10.1 Balloon

A share `b` of the principal is paid with the last installment.

```
B           = round(P × b)
Installment = (P − B / (1+r)^n) × r × (1+r)^n / ((1+r)^n − 1)
Last        = regular installment + remaining balance
```

Example: P = 100,000; 13% per year; 12 months; balloon 30% → installments **6,577.21**, last installment **36,577.20**, total interest 8,926.51.

### 10.2 Step (up or down)

Installment changes by `g%` (or a fixed amount) every `k` periods. The base installment `I₀` is found so that the present value of all installments equals `P`:

```
Σ_{j=1..n} I₀ × (1+g)^floor((j−1)/k) / (1+r)^j = P
```

Solve for `I₀` in closed form (it is linear in `I₀`), round, then generate the table on the declining balance; the last installment absorbs rounding. Reject settings where any installment would be smaller than the period's interest (negative amortization) unless the product allows it.

### 10.3 Interest-only, then amortize

For the first `m` periods: installment = `round(Balance × r)` (interest only). From period `m+1`: annuity on `P` over `n − m` periods.
Example: P = 100,000; 13%; 12 months with 3 interest-only → 3 × **1,083.33**, then 9 × **11,721.61**.

### 10.4 Bullet

- `InterestPeriodic`: each period pays interest only; principal is due with the last installment.
- `AllAtMaturity`: one payment at maturity = `P + round(P × AnnualRate × days / DaysInYear)`.

### 10.5 Seasonal

The product lists the **payment months** (e.g. Tir, Yekatit, Megabit). In other months nothing is due.

- `NonPaymentMonthInterest = Capitalize` (default): interest for non-payment months is added to the balance; installments in payment months are an annuity that clears the balance by maturity.
- `NonPaymentMonthInterest = Due`: interest is still due monthly; principal is repaid only in payment months, split equally (or by weights).
- Missing a seasonal installment makes the loan past due from that date, like any other installment.

### 10.6 Custom pattern

The product (or the loan, if allowed) defines principal percentages per installment `p₁ … pₙ` with Σ pₖ = 100%.

```
Principal_k = round(P × p_k)       (remainder on last)
Interest_k  = round(OpeningBalance_k × r)
```

### 10.7 Manual

The officer enters due dates and principal amounts; interest is computed on the declining balance (or entered for interest-free products). Validation: dates strictly increasing, Σ principal = P, first date after disbursement, within maximum term. Needs approval like any other schedule change.

### 10.8 Tranche disbursement

Each tranche has a planned date, amount and conditions (e.g. construction stage reached). Interest is calculated only on the amounts disbursed. The schedule is regenerated after each tranche, keeping the original maturity unless the product says otherwise.

## 11. Group and rotating products

### 11.1 Iqub (rotating saving)

- A circle has `N` members, contribution `C` per round, round frequency, and `N` rounds.
- Pot per round = `N × C`. Payout = `Pot − SACCO fee` (fee % or fixed, from the product).
- Payout order: `FIXED_ORDER` (set when the circle starts), `LOTTERY_EACH_ROUND` (random draw among members not yet paid, recorded with witnesses and the seed), or `BIDDING` (members bid a discount; the winner receives `Pot − discount − fee`; the discount is shared equally among the other members or kept as income, as configured).
- Payout goes to the winner's voluntary account (default) or in cash.
- Members who have received the pot must keep contributing until the cycle ends. If configured, a guarantor or a pledge equal to the remaining contributions is required before payout.
- Late contribution: penalty per the product; if a member defaults, recovery uses their pledge or guarantors; the circle's payout can be delayed per the product rule.
- Accounting: contributions credit an **Iqub pool** liability account per circle; payout debits it. The pool must be zero at cycle end.

Example: 10 members × 1,000 ETB monthly → pot 10,000; fee 2% → payout **9,800** each round; total fees 2,000 over the cycle.

### 11.2 Group loans with joint liability

- A solidarity group has between `MinMembers` and `MaxMembers` members; each member gets an individual sub-loan under one group loan.
- **Group guarantee:** each member pledges `GroupPledgePercent` of their own loan from savings into a group guarantee; optionally all members also guarantee each other pro-rata.
- If a member is past due ≥ `GroupDefaultDays`:
  1. Use the defaulting member's own pledge.
  2. Then other members' group pledges pro-rata (largest remainder), each capped at their pledge.
  3. Amounts recovered become receivables from the defaulting member (as for guarantors, §4.4).
- If `BlockNewLoansWhileGroupInArrears`, no member of the group can get a new loan while any member is in arrears.
- Group repayment can be collected as one payment and split by each member's installment due.

### 11.3 Joint and minor accounts

- **Joint:** holders and a signing rule (`ANY_ONE`, `ALL`, `N_OF_M`). Withdrawals need the required signatures (recorded by the teller). Interest and statements go to all holders. On a holder's death, the account follows the product rule (survivor takes over, or frozen for estate).
- **Minor:** account holder is the child; a guardian signs. At `ConversionAge` the account converts to an individual account after KYC of the new adult member.

## 12. Other saving behaviours

### 12.1 Recurring deposit

- Fixed installment `A` every period for `n` periods; rate fixed at opening.
- Interest accrues on the daily balance like other savings and is credited at maturity (or per posting frequency).
- Missed installments: penalty per product; after `MaxMissedInstallments` the account converts to a voluntary account or is closed with reduced interest, as configured.

### 12.2 Loyalty bonus

If the account has no withdrawals in the bonus period, an extra rate `BonusRate` is applied to the period's interest base and posted with the period's interest. One withdrawal forfeits that period's bonus only.

### 12.3 Goal saving

Locked until the target amount or target date is reached (`LockUntil`). Early release needs approval and may apply the early-withdrawal penalty.

### 12.4 Profit share (interest-free)

No rate is promised. When the SACCO declares the profit for the period, the share for profit-sharing savings is distributed by each account's average balance × days, using the agreed ratio, with the largest remainder split.
