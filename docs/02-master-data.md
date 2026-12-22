# 02 — Master Data Specification

**Status:** Draft v0.1 (2026-11-29)
**Related:** [01 Requirements](01-requirements.md) · [03 Business Rules](03-business-rules.md) · [05 Data Model](05-data-model.md) · [11 Product Engine](11-product-engine.md)

Master data is everything a SACCO configures instead of the developers coding it. In Ethiopia each SACCO sets its own rates, limits and loan rules in its bylaws, so this module is the heart of the system.

---

## 1. Principles

1. **Everything per tenant.** Every master data record has a `TenantId`. One SACCO's products are never visible to another.
2. **Effective-dated versions.** Products, rates, fees and rules are stored as versions with `EffectiveFrom` and `EffectiveTo`. A calculation for a given date always uses the version valid on that date. Old versions are never edited once used.
3. **Maker-checker.** A change is saved as a pending version and becomes active only after a different user approves it.
4. **No hard-coded rules.** If a rule might differ between SACCOs, it is a parameter. Defaults come from the tenant template.
5. **Bilingual.** Names and descriptions shown to members have English and Amharic values (`NameEn`, `NameAm`).
6. **Validated.** Every parameter has type, range and cross-field validation (for example `MinAmount ≤ MaxAmount`).
7. **Codes are stable.** Each record has a short `Code` unique within the tenant, used in imports, reports and GL mapping. Codes cannot change after first use.
8. **Products are composed of parts.** A saving or loan product is a template plus one part per slot, each with its own settings ([11 Product Engine](11-product-engine.md)). The parameter tables in §6 and §8 are the settings of the most common parts; the API publishes every part's full schema, and the settings screens are generated from it.

### 1.1 Lifecycle of a configurable record

```
Draft ──submit──► Pending Approval ──approve──► Active ──suspend──► Suspended
   ▲                    │                         │                    │
   └──── return ────────┘                         └──── retire ───► Retired
```

- **Draft:** editable by the maker.
- **Pending Approval:** locked; checker approves, rejects or returns it.
- **Active:** new accounts can be opened; parameter changes create a new version.
- **Suspended:** no new accounts; existing accounts continue.
- **Retired:** no new accounts, hidden from selection lists; existing accounts continue until closed.

---

## 2. Tenant settings

| Parameter | Type | Example / default | Notes |
|---|---|---|---|
| BaseCurrency | code | `ETB` | Single currency in Release 1 |
| CurrencyDecimals | int | 2 | Birr and santim |
| DisplayCalendar | enum | `Ethiopian` | Ethiopian or Gregorian; users can switch |
| FiscalYearStart | month-day | Hamle 1 (≈ 8 July) | Ethiopian government fiscal year; configurable |
| ScheduleCalendar | enum | `Ethiopian` | Calendar used to compute monthly due dates (see [03 §6](03-business-rules.md#6-calendar-and-dates)) |
| PagumeRule | enum | `SkipPagume` | How periodic schedules treat the 13th month |
| RoundingMode | enum | `HalfUp` | `HalfUp` (ties away from zero, same as PostgreSQL) or `HalfEven` (banker's); applied only through the `MoneyRounding` service |
| DayCountBasis | enum | `Actual/365` | `Actual/365`, `Actual/360`, `30/360` |
| WorkingDays | set | Mon–Sat | |
| HolidayShiftRule | enum | `NextWorkingDay` | `NextWorkingDay`, `PreviousWorkingDay`, `NoShift` |
| AccountingBasis | enum | `Accrual` | `Accrual` or `Cash` |
| DefaultLanguage | enum | `am` | `am` or `en` |
| WithholdingTaxOnInterest | rate | to confirm | Applies to savings interest if required |
| WithholdingTaxOnDividend | rate | to confirm | |
| StatutoryReserveRate | rate | per proclamation and bylaws | Used in year-end surplus allocation |
| LoanableFundsCapRate | rate | 80% (to confirm) | Used for the regulatory liquidity check |
| BusinessDate | date | system managed | Moves forward at end of day |

## 3. Organisation

| Entity | Key fields |
|---|---|
| Branch | Code, NameEn, NameAm, Region, Zone, Woreda, Kebele, Phone, Manager, Status |
| Employer | Code, Name, TIN, Contact, PayrollCycle, PayrollDay, RemittanceAccount, DeductionFileFormat, Status |
| Bank account (SACCO's own) | Bank, Branch, AccountNumber, GL account |
| Cash drawer / vault | Branch, Name, GL account, Max cash limit |

## 4. Reference lists

Simple, tenant-editable lists with `Code`, `NameEn`, `NameAm`, `SortOrder`, `IsActive`:

- Member categories (Individual, Employee, Youth, Women, Group, Institution)
- KYC document types (Fayda ID, Kebele ID, Passport, Driving licence, Employer letter, Photo) with `IsMandatory`, `HasExpiry`
- Relationship types (Spouse, Child, Parent, Sibling, Other)
- Regions, zones, woredas (seeded nationally, tenant can add)
- Occupations
- Loan purposes (Business, Education, Health, Housing, Vehicle, Emergency, Agriculture, Consumption)
- Collateral types (Title deed, Vehicle libre, Fixed deposit, Salary assignment, Machinery, Other) with default haircut %
- Exit reasons, rejection reasons, reversal reasons, hold reasons
- Holidays (date, name, recurring rule; Ethiopian holidays seeded)

## 5. Share product

| Parameter | Type | Example |
|---|---|---|
| Code, NameEn, NameAm | text | `SHR`, Ordinary Share, … |
| ParValue | money | 250.00 |
| MinShares | int | 6 |
| MaxShares | int | null (no limit) or a cap |
| MaxHoldingPercentOfTotal | rate | e.g. 10% (if bylaws cap one member's holding) |
| AllowInstalmentPurchase | bool | false |
| AllowTransfer | bool | true, requires approval |
| RefundOnExit | enum | `AtPar` |
| RefundNoticeDays | int | 30 |
| DividendBasis | enum | `YearEndBalance`, `WeightedAverageMonthly` |
| MinMonthsForDividend | int | 0 |
| GL mapping | accounts | Share capital, Dividend payable |

## 6. Saving product

Saving products are built from a **template** and **parts** (slots: Ownership, Contribution, Withdrawal, Return, Term, Loan link, Penalties — see [11 §3](11-product-engine.md#3-saving-parts-catalog)). The groups below are the settings of the standard parts. Rotating (Iqub), joint, minor, group, recurring and loyalty-bonus settings are defined in [11 Product Engine](11-product-engine.md) and [03 §11–12](03-business-rules.md#11-group-and-rotating-products).

### 6.1 General

| Parameter | Type | Example | Applies to |
|---|---|---|---|
| Code, NameEn, NameAm, Description | text | `CMP`, Compulsory Saving | all |
| Template | ref | `Compulsory saving`, `Voluntary saving`, `Fixed deposit`, `Recurring deposit`, `Goal saving`, `Iqub`, … | all |
| Parts | per slot | e.g. Withdrawal = `ON_EXIT_ONLY`, Return = `INTEREST_DAILY_BALANCE` | all |
| IsMandatoryForMembers | bool | true | Blocked |
| AutoOpenOnMembership | bool | true | Blocked |
| MaxAccountsPerMember | int | 1 | all |
| EligibleMemberCategories | set | all | all |
| MinOpeningBalance | money | 0 | all |
| MinBalance | money | 0 | all |
| MaxBalance | money | null | all |
| MinDepositAmount | money | 10.00 | all |
| DormancyDays | int | 180 | all |
| AllowNegativeBalance | bool | false | all |
| Status, Version, EffectiveFrom, EffectiveTo | | | all |

### 6.2 Contribution (blocked saving)

| Parameter | Type | Example |
|---|---|---|
| ContributionBasis | enum | `FixedAmount`, `PercentOfSalary` |
| DefaultContributionAmount | money | 500.00 |
| ContributionPercent | rate | e.g. 5% of gross salary |
| MinContributionAmount / MaxContributionAmount | money | 500 / null |
| ContributionFrequency | enum | `Monthly` (default), `Weekly`, `Quarterly` |
| ContributionDueDay | int | 30 (Ethiopian month day) |
| AllowMemberToChangeAmount | bool | true (with approval) |
| MinMonthsBetweenAmountChanges | int | 6 |
| ArrearsGraceDays | int | 10 |
| MissedContributionPenalty | ref | → Penalty rule |
| MonthsInArrearsToBlockLoan | int | 2 |

### 6.3 Withdrawal

| Parameter | Type | Example |
|---|---|---|
| WithdrawalPolicy | enum | `NotAllowed`, `OnExitOnly`, `PartialRelease`, `Free` |
| PartialReleaseRule | enum | `AboveMinimum`, `PercentPerYear`, `AfterYears` |
| PartialReleaseValue | number | e.g. 25% per year, or after 5 years |
| PartialReleaseRequiresApproval | bool | true |
| NoticeDays | int | 0 |
| MaxWithdrawalPerTransaction | money | null |
| MaxWithdrawalsPerMonth | int | null |
| MaxWithdrawalAmountPerDay | money | null |
| WithdrawalFee | ref | → Fee rule |
| ExitPayoutNoticeDays | int | 30 |

### 6.4 Interest / profit

| Parameter | Type | Example |
|---|---|---|
| InterestBearing | bool | true |
| ReturnType | enum | `Interest`, `ProfitShare` (interest-free products) |
| RateTable | ref | → Interest rate table (effective-dated, can be tiered) |
| CalculationBalance | enum | `DailyBalance`, `MinimumMonthlyBalance`, `AverageMonthlyBalance` |
| DayCountBasis | enum | inherit tenant or override |
| MinBalanceForInterest | money | 100.00 |
| AccrualFrequency | enum | `Daily` |
| PostingFrequency | enum | `Monthly`, `Quarterly`, `SemiAnnual`, `Annual` |
| PostingDay | enum | `PeriodEnd` |
| Compounding | bool | true (posted interest earns interest) |
| PostTo | enum | `SameAccount`, `LinkedVoluntaryAccount` |
| ForfeitOnEarlyClose | bool | false |
| ApplyWithholdingTax | bool | per tenant |

### 6.5 Loan and guarantee link

| Parameter | Type | Example |
|---|---|---|
| CountsForLoanEligibility | bool | true |
| EligibilityWeight | rate | 100% (voluntary might be 50%) |
| CanBePledgedForOwnLoan | bool | true |
| CanBePledgedAsGuarantee | bool | true |
| MaxPledgePercent | rate | 100% |

### 6.6 Fixed-term specific

| Parameter | Type | Example |
|---|---|---|
| AllowedTermsMonths | list | 3, 6, 12, 24 |
| RateFixedAtOpening | bool | true |
| MaturityInstruction | enum | `PayToAccount`, `RollOverPrincipal`, `RollOverAll` |
| EarlyBreakAllowed | bool | true |
| EarlyBreakPenalty | ref | → Penalty rule (e.g. rate reduced to voluntary rate) |

### 6.7 Goal specific

| Parameter | Type | Example |
|---|---|---|
| RequiresTargetAmount | bool | true |
| RequiresTargetDate | bool | true |
| LockUntil | enum | `TargetDate`, `TargetAmount`, `Either` |

### 6.8 GL mapping

Savings control (liability), interest expense, interest payable, withholding tax payable, fee income, penalty income, dormant accounts control.

## 7. Interest rate table

| Field | Type | Notes |
|---|---|---|
| RateTableId, Code | | One table per product (or shared) |
| EffectiveFrom, EffectiveTo | date | Non-overlapping per table |
| TierBasis | enum | `None`, `Balance`, `Term`, `Amount` |
| Tiers[] | list | `From`, `To`, `AnnualRate` |
| AnnualRate | numeric(9,6) | When no tiers; stored as a fraction (0.070000 = 7%) |
| ApprovedBy, ApprovedAt | | |

Rules: periods cannot overlap; a new version closes the previous one (`EffectiveTo = new.EffectiveFrom − 1 day`); a version that has been used in a posted calculation cannot be edited, only superseded.

## 8. Loan product

### 8.1 General and limits

| Parameter | Type | Example |
|---|---|---|
| Code, NameEn, NameAm, Purpose(s) | | `DEV`, Development Loan |
| Template | ref | `Development loan`, `Seasonal agricultural loan`, `Group loan`, `Murabaha`, … |
| Borrower | part | `INDIVIDUAL`, `GROUP_JOINT_LIABILITY`, `INSTITUTIONAL` |
| EligibleMemberCategories | set | |
| MinAmount / MaxAmount | money | 5,000 / 500,000 |
| MinTermMonths / MaxTermMonths | int | 6 / 60 |
| MaxActiveLoansOfThisProduct | int | 1 |
| MaxActiveLoansTotal | int | 2 |
| CurrencyCode | | ETB |

### 8.2 Pricing

| Parameter | Type | Example |
|---|---|---|
| PricingType | part | `INTEREST`, `MURABAHA`, `QARD_HASAN`, `FEE_ONLY` |
| InterestMethod | part | `FLAT`, `DECLINING_EQUAL_INSTALLMENT`, `DECLINING_EQUAL_PRINCIPAL`, `DAILY_ON_OUTSTANDING` |
| ScheduleShape | part | `REGULAR`, `BALLOON`, `STEP`, `INTEREST_ONLY_THEN_AMORTIZE`, `BULLET`, `SEASONAL`, `CUSTOM_PATTERN`, `MANUAL` (settings in [03 §10](03-business-rules.md#10-schedule-shapes)) |
| Disbursement | part | `SINGLE`, `TRANCHES`, `TO_THIRD_PARTY` |
| RateTable | ref | effective-dated, e.g. 13% annual |
| RateFixedAtDisbursement | bool | true |
| MarkupRate | rate | for Murabaha |
| InterestCalculationBasis | enum | `PerInstallmentPeriod`, `DailyOnOutstanding` |
| RepaymentFrequency | part | `MONTHLY`, `WEEKLY`, `BIWEEKLY`, `QUARTERLY`, `SEMI_ANNUAL`, `ANNUAL`, `CUSTOM_MONTHS` |
| GracePeriodMonths | int | 0 |
| GraceType | enum | `PrincipalOnly`, `PrincipalAndInterest` |
| InterestDuringGrace | enum | `Charged`, `Capitalized`, `Waived` |
| FirstRepaymentRule | enum | `NextDueDayAfterOneFullPeriod` |
| InstallmentRounding | enum | round to 1.00 / 0.05 / 0.01; remainder on last installment |

### 8.3 Eligibility

| Parameter | Type | Example |
|---|---|---|
| MinMembershipMonths | int | 6 |
| MinConsecutiveContributionMonths | int | 6 |
| MaxContributionArrearsMonths | int | 0 |
| SavingsRuleType | enum | `Multiplier` (loan ≤ savings × N) or `RequiredSavingsRatio` (savings ≥ X% of loan) |
| SavingsMultiplier | number | 3 |
| RequiredSavingsRatio | rate | 25% |
| SavingsProductsCounted | set | Blocked + Voluntary with weights |
| MaxDeductionPercentOfNetSalary | rate | 33% (to confirm against labour law) |
| MinAge / MaxAgeAtMaturity | int | 18 / 65 |
| RequiresNoOtherArrears | bool | true |
| AllowOutstandingLoanAtApplication | bool | true (counted against limits) |

### 8.4 Fees

List of fee rules, each with: FeeType, Basis (`Fixed`, `PercentOfAmount`), Value, Min, Max, Timing (`AtApplication`, `AtDisbursement`, `Periodic`, `AtSettlement`), Collection (`DeductFromDisbursement`, `Capitalize`, `PaySeparately`), GL account. Examples: application fee, processing fee 1%, loan insurance 0.5%, stamp duty.

### 8.5 Penalties

| Parameter | Type | Example |
|---|---|---|
| OverduePenaltyType | enum | `None`, `FixedPerInstallment`, `RateOnOverduePrincipal`, `RateOnOverdueInstallment` |
| OverduePenaltyRate | rate | 2% per month (to confirm per SACCO) |
| PenaltyGraceDays | int | 5 |
| PenaltyCap | enum/money | e.g. max 10% of installment |
| PenaltyForInterestFree | enum | `CharityFund` (not income; see business rules) |
| EarlySettlementFee | ref | → Fee rule or none |

### 8.6 Repayment allocation

Ordered list, default: `Penalty → Fees → Interest → Principal`. Option: oldest installment first vs component first.

### 8.7 Guarantor rules

| Parameter | Type | Example |
|---|---|---|
| GuarantorsRequired | enum | `Always`, `AboveOwnSavings`, `AboveAmount`, `Never` |
| GuarantorThresholdAmount | money | 50,000 |
| MinGuarantors / MaxGuarantors | int | 2 / 6 |
| RequiredCoverPercent | rate | 100% of (loan − own pledged savings) |
| OwnSavingsCountAsCover | bool | true |
| GuarantorMinMembershipMonths | int | 6 |
| GuarantorMustHaveNoArrears | bool | true |
| GuarantorCapacityFactor | number | 1.0 × eligible savings |
| GuarantorCapacitySavingsProducts | set | Blocked only |
| MaxLoansGuaranteedPerMember | int | 3 |
| AllowSelfGuarantee | bool | true (via own savings) |
| AllowGuarantorWithOwnActiveLoan | bool | true (capacity reduced by own loan) |
| AllowSpouseAsGuarantor | bool | false |
| SameEmployerRequired | bool | false |
| ConsentMethod | enum | `Signature`, `OTP`, `Portal` |
| LockTiming | enum | `AtApproval`, `AtDisbursement` |
| ReleaseMethod | enum | `ProRataToPrincipalRepaid`, `OnFullSettlement` |
| DefaultDaysToNotifyGuarantors | int | 30 |
| DefaultDaysToRecoverFromGuarantors | int | 90 |
| RecoveryOrder | enum | `BorrowerSavingsThenGuarantorsProRata` |
| GuarantorRecoveryTreatment | enum | `ReceivableFromBorrower`, `ConvertToGuarantorLoan` |

### 8.8 Collateral rules

| Parameter | Type | Example |
|---|---|---|
| CollateralRequired | enum | `Never`, `AboveAmount`, `Always` |
| CollateralThresholdAmount | money | 300,000 |
| AcceptedCollateralTypes | set | Title deed, Vehicle libre |
| RequiredCoverageRatio | rate | 125% of loan |
| ValuationMaxAgeMonths | int | 12 |
| InsuranceRequired | bool | true for vehicle |

### 8.9 Approval and other

| Parameter | Type | Example |
|---|---|---|
| ApprovalMatrix | ref | → Approval rule set |
| AllowTopUp | bool | true |
| TopUpMinPercentRepaid | rate | 50% |
| AllowReschedule | bool | true |
| MaxReschedules | int | 1 |
| AllowTrancheDisbursement | bool | false |
| DisbursementChannel | set | `ToVoluntaryAccount`, `Cash`, `BankTransfer` |
| DelinquencyProfile | ref | → Delinquency buckets |
| GL mapping | accounts | Loan portfolio, interest income, interest receivable, penalty income, fee income, provision expense, loan loss reserve, write-off, recovery income, charity fund (interest-free) |

## 9. Fee and penalty rules (shared)

| Field | Notes |
|---|---|
| Code, NameEn, NameAm | |
| AppliesTo | Membership, Share, Saving, Loan, Transaction |
| Trigger | Event that charges it (registration, withdrawal, statement request, missed contribution, overdue, early break, …) |
| Basis | Fixed, PercentOfAmount, PercentOfBalance, RatePerDay, RatePerMonth |
| Value, Min, Max | |
| Waivable, WaiverApprovalRole | |
| TaxApplicable | VAT or stamp duty if any (to confirm) |
| GL account | |
| EffectiveFrom / EffectiveTo | |

Examples: registration fee 500 ETB, passbook replacement, statement fee, withdrawal fee, missed contribution penalty (fixed 50 ETB or % of missed amount).

## 10. Delinquency and provisioning profile

| Bucket | Days past due | Provision % (example only) |
|---|---|---|
| Current | 0 | 1% |
| Watch | 1–30 | 5% |
| Substandard | 31–90 | 25% |
| Doubtful | 91–180 | 50% |
| Loss | > 180 | 100% |

Buckets and percentages are fully configurable per tenant. Confirm the values each SACCO must use with its auditor and the cooperative authority.

## 11. Approval matrix

| Field | Example |
|---|---|
| Action | `loan.approve`, `withdrawal.approve`, `reversal.approve`, `masterdata.approve`, `writeoff.approve`, `journal.approve` |
| Product (optional) | DEV loan |
| AmountFrom / AmountTo | 0 – 50,000 |
| Approver | Role (Manager) or Committee (Credit Committee) |
| QuorumRequired | 3 of 5 members |
| Sequence | 1, 2 (multi-level) |
| MaxDaysToDecide | 7 (escalate after) |

## 12. Chart of accounts and GL mapping

- Tenant receives a template chart of accounts at onboarding; codes and names are editable.
- Accounts: Code, NameEn, NameAm, Type (Asset, Liability, Equity, Income, Expense), Parent, IsControlAccount, IsPostingAllowed, Branch-specific flag.
- **GL mapping** links each product + event to a debit and credit account, for example:

| Product | Event | Debit | Credit |
|---|---|---|---|
| CMP saving | Deposit (cash) | Teller cash | Compulsory savings control |
| CMP saving | Interest posting | Interest expense | Compulsory savings control |
| DEV loan | Disbursement to account | Loan portfolio | Voluntary savings control |
| DEV loan | Interest repayment | Teller cash | Loan interest income |
| DEV loan | Penalty charge | Penalty receivable | Penalty income |

The posting engine refuses to post a transaction if any mapping is missing.

## 13. Transaction types and number sequences

- **Transaction types:** Code, Name, Direction, Channels allowed, Requires approval above, Fee rules, GL mapping, Reversible.
- **Sequences:** Entity (Member, Account, Loan, Receipt, Journal), Pattern (e.g. `{BR}-{YYYY}-{SEQ:6}`), Scope (tenant or branch), Reset (never, yearly). Gaps are allowed but logged.

## 14. Notification templates

Event, Channel (SMS, Email), Language, Body with placeholders (`{MemberName}`, `{Amount}`, `{Balance}`, `{DueDate}`), IsActive.

## 15. Product templates, groups, conditions and custom fields

| Entity | Key fields | Notes |
|---|---|---|
| Product template | Code, NameEn, NameAm, Kind (Saving/Loan), Scope (Platform or Tenant), slot → default part + default settings, locked fields | Data, not code. Platform templates can be copied by tenants |
| Part feature flag | Tenant, PartCode, Enabled | Set by platform admins |
| Group | Code, Name, Type (Iqub circle, Solidarity group, Women's group, Other), Branch, Leader, Secretary, MeetingFrequency, Status | Members with roles and join/leave dates |
| Iqub circle settings | Contribution per round, Round frequency, Members (= rounds), Payout order method, Fee, Bidding discount sharing, Pledge/guarantor rule for paid members | Linked to an Iqub product |
| Condition | Name, Usage (Eligibility, RateTier, FeeWaiver, ApprovalRouting, Notification), Expression tree (JSON) | Built in the UI; evaluated safely |
| Custom member field | Code, LabelEn, LabelAm, Type (text, number, date, list), Options, Required, Visible in portal | Usable in forms and conditions |
