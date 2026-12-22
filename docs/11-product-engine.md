# 11 — Product Engine (new products without code)

**Status:** Draft v0.1 (2026-11-29)
**Related:** [02 Master Data](02-master-data.md) · [03 Business Rules](03-business-rules.md) · [05 Data Model](05-data-model.md) · [08 Decisions ADR-013](08-decisions.md)

---

## 1. Goal

A SACCO must be able to create **any new saving or loan product** — including new *kinds* such as Iqub-style rotating savings, group loans with joint liability, balloon, step-up, seasonal and interest-free products — **through configuration screens only**, with maker-checker approval, and with **no code change and no deployment**.

### The honest boundary

The engine ships with a **catalog of parts** covering every behaviour listed in this document. Any product that can be described as a combination of those parts and their settings is pure configuration. Code is only needed if someone invents a behaviour that no part covers (for example a completely new repayment formula or a new external integration). That case follows the recipe in §9, and once the new part exists, every SACCO can use it through configuration too.

## 2. Concepts

| Concept | What it is | Who creates it |
|---|---|---|
| **Part** | A behaviour implemented once in code, with a typed settings schema. Example: `SCHEDULE.BALLOON`, `WITHDRAWAL.ON_EXIT_ONLY`, `CONTRIBUTION.ROTATING`. | Developers (rarely) |
| **Slot** | A place in a product where exactly one part (or a list of parts) plugs in. Example: a loan has slots `Pricing`, `InterestMethod`, `ScheduleShape`, `Frequency`, `Disbursement`, `Security[]`, `Eligibility[]`, `Fees[]`, `Penalties[]`, `Allocation`. | Developers (fixed design) |
| **Template** | A preset that fills slots with default parts and settings and can lock some fields. Example: "Iqub", "Seasonal agricultural loan", "Emergency loan". Stored as **data**. | Platform admin (shared) or tenant (own) |
| **Product** | A tenant's sellable product, created from a template (or from scratch), versioned and approved. | Master Data Officer + checker |
| **Condition** | A rule built in the UI from a whitelisted attribute catalog (field, operator, value), stored as a JSON expression tree and evaluated safely. Used for eligibility, pricing tiers, fee waivers and approval routing. | Master Data Officer |

```
Template (data) ──creates──► Product ──has──► Versions (effective-dated, approved)
                                          └── each version: Slot → Part + Settings (validated by the part's schema)
```

## 3. Saving parts catalog

| Slot | Parts | Notes |
|---|---|---|
| **Ownership** | `INDIVIDUAL`, `JOINT` (signing rule: any one / all / N of M), `GROUP` (registered group as holder), `MINOR` (guardian signs until age X, then converts) | Joint and minor accounts link several members to one account |
| **Contribution** | `NONE`, `FIXED_REGULAR`, `PERCENT_OF_SALARY`, `RECURRING_PLAN` (fixed amount for N periods), `ROTATING` (Iqub round contribution), `FLEXIBLE_TARGET` (any amount toward a target) | Each with frequency, due day, grace, arrears and penalty settings |
| **Withdrawal** | `NOT_ALLOWED`, `ON_EXIT_ONLY`, `PARTIAL_RELEASE` (above minimum / % per year / after N years), `FREE_WITH_LIMITS`, `NOTICE_REQUIRED`, `ON_MATURITY_ONLY`, `ON_GOAL_REACHED`, `ROTATION_PAYOUT_ONLY` | Limits, notice days, fees, approval |
| **Return** | `NONE`, `INTEREST_DAILY_BALANCE`, `INTEREST_MIN_BALANCE`, `INTEREST_AVG_BALANCE`, `INTEREST_FIXED_AT_OPENING`, `LOYALTY_BONUS` (extra rate if no withdrawals in the period), `PROFIT_SHARE` (Mudarabah-style, posted when profit is declared) | All rates via effective-dated rate tables; tiers by balance, term or **condition** |
| **Term** | `NONE`, `FIXED_TERM`, `RECURRING_TERM`, `GOAL` (amount and/or date), `ROTATION_CYCLE` | Maturity instruction: pay out, roll over principal, roll over all, transfer |
| **Loan link** | `ELIGIBILITY_WEIGHT`, `PLEDGEABLE_OWN`, `PLEDGEABLE_GUARANTEE` | Weight %, max pledge % |
| **Penalties** | `MISSED_CONTRIBUTION`, `EARLY_WITHDRAWAL`, `EARLY_BREAK_RATE_REDUCTION`, `BELOW_MINIMUM_FEE`, `DORMANCY_FEE` | Charge rules from the fee/penalty catalog |

### Saving templates shipped by default (all data, editable)

| Template | Ownership | Contribution | Withdrawal | Return | Term |
|---|---|---|---|---|---|
| Compulsory (blocked) saving | Individual | Fixed regular or % salary | On exit only | Interest, daily balance | None |
| Voluntary saving | Individual | None | Free with limits | Interest, min balance | None |
| Fixed deposit | Individual / Joint | None | On maturity only | Fixed at opening | Fixed term |
| Recurring deposit | Individual | Recurring plan | On maturity only | Fixed at opening | Recurring term |
| Goal saving (school fees, housing, holiday) | Individual | Flexible target | On goal reached | Interest | Goal |
| Child / youth saving | Minor | Flexible | Notice required | Interest + loyalty bonus | None |
| Joint saving | Joint (any one / all) | None | Free with limits | Interest | None |
| Women's or group saving | Group | Fixed regular | Partial release | Interest | None |
| **Iqub (rotating saving)** | Group (circle) | Rotating | Rotation payout only | None | Rotation cycle |
| Interest-free saving | Individual | Any | Any | Profit share or none | Any |

## 4. Loan parts catalog

| Slot | Parts | Notes |
|---|---|---|
| **Borrower** | `INDIVIDUAL`, `GROUP_JOINT_LIABILITY` (sub-loans to members of a group, cross-guaranteed), `INSTITUTIONAL` | Group loans use the group register (§6) |
| **Pricing** | `INTEREST`, `MURABAHA` (cost-plus markup), `QARD_HASAN` (service fee only), `FEE_ONLY` | Interest-free parts never accrue time-based interest |
| **Interest method** | `FLAT`, `DECLINING_EQUAL_INSTALLMENT`, `DECLINING_EQUAL_PRINCIPAL`, `DAILY_ON_OUTSTANDING` | Only for `INTEREST` pricing |
| **Schedule shape** | `REGULAR`, `BALLOON` (% of principal at the end), `STEP` (installment rises or falls by % or amount every N periods), `INTEREST_ONLY_THEN_AMORTIZE` (first N periods), `BULLET` (principal at maturity; interest periodic or at maturity), `SEASONAL` (payments only in chosen months, e.g. harvest months), `CUSTOM_PATTERN` (% of principal per installment), `MANUAL` (officer-entered schedule, validated and approved) | Formulas in [03 §10](03-business-rules.md#10-schedule-shapes) |
| **Frequency** | `WEEKLY`, `BIWEEKLY`, `MONTHLY`, `QUARTERLY`, `SEMI_ANNUAL`, `ANNUAL`, `CUSTOM_MONTHS` | Ethiopian or Gregorian schedule calendar |
| **Disbursement** | `SINGLE`, `TRANCHES` (planned tranches with conditions and approval), `TO_THIRD_PARTY` (pay a supplier, e.g. for Murabaha or asset loans) | |
| **Security** (list) | `GUARANTORS`, `OWN_SAVINGS_PLEDGE`, `COLLATERAL`, `GROUP_GUARANTEE`, `EMPLOYER_GUARANTEE`, `INSURANCE` | Each with its own settings; combinations allowed |
| **Eligibility** (list) | `MEMBERSHIP_MONTHS`, `CONTRIBUTION_MONTHS`, `NO_CONTRIBUTION_ARREARS`, `SAVINGS_MULTIPLIER`, `SAVINGS_RATIO`, `REPAYMENT_CAPACITY`, `AGE_AT_MATURITY`, `MAX_ACTIVE_LOANS`, `NO_ARREARS_ELSEWHERE`, `PAST_PERFORMANCE` (max DPD on previous loans), `CONDITION` (free condition builder) | Each rule returns pass/fail with expected vs actual |
| **Fees / penalties** (list) | From the fee and penalty catalog | Late charges on interest-free products go to the charity fund |
| **Allocation** | `PENALTY_FEES_INTEREST_PRINCIPAL`, `INTEREST_PRINCIPAL_FEES_PENALTY`, `OLDEST_INSTALLMENT_FIRST`, `COMPONENT_FIRST` | |
| **Special behaviour** | `SALARY_ADVANCE` (single repayment at next payroll), `FAST_TRACK_APPROVAL` (simplified approval route), `TOP_UP_ALLOWED`, `RESCHEDULE_ALLOWED` | |

### Loan templates shipped by default (all data, editable)

| Template | Key parts |
|---|---|
| Development / business loan | Individual · Interest · Declining equal installment · Regular · Monthly · Guarantors + own savings |
| Emergency loan | Individual · Interest · Flat · Regular · Monthly · Fast-track approval · Own savings |
| School fees loan | Individual · Interest · Declining · Regular · Monthly · eligibility condition "has dependants" (optional) |
| Salary advance | Individual · Fee only or flat · Bullet · Salary advance · Employer guarantee |
| Vehicle / asset loan | Individual · Interest · Declining · Regular · Collateral + insurance · To third party |
| **Seasonal agricultural loan** | Individual or group · Interest · Declining · Seasonal (harvest months) · Custom months |
| **Balloon loan** | Individual · Interest · Declining · Balloon 30% |
| **Step-up loan** (rising income) | Individual · Interest · Declining · Step +10% every 12 months |
| **Group loan (joint liability)** | Group · Interest · Declining · Regular · Weekly or monthly · Group guarantee |
| **Murabaha (asset)** | Individual · Murabaha · Regular · To third party · Guarantors |
| **Qard Hasan** | Individual · Qard Hasan · Regular · Own savings |

## 5. How a product is built from parts

1. Officer chooses **New product → template** (or blank).
2. The screen shows one section per slot. Each section lists the compatible parts; choosing a part shows **its settings form**, generated from the part's schema (labels and help in English and Amharic).
3. The engine validates:
   - each part's settings against its schema;
   - **compatibility** between parts (e.g. `ROTATION_PAYOUT_ONLY` requires `CONTRIBUTION.ROTATING`; `MURABAHA` forbids interest methods; `GROUP_JOINT_LIABILITY` requires `GROUP_GUARANTEE` or another security);
   - that every **GL event** the parts emit is mapped to accounts.
4. **Simulator:** before submitting, the officer runs sample scenarios (e.g. "loan of 100,000 for 24 months", "member saving 500 a month for 2 years") and sees schedules, interest, fees, penalties and journal entries. The checker sees the same simulation.
5. Submit → approve (maker-checker) → active from the effective date.

## 6. Group register (for Iqub, group savings and group loans)

- **Groups** are tenant-level records: name, type (Iqub circle, solidarity group, women's group, cooperative sub-group), leader, secretary, meeting frequency, members with roles, status.
- **Iqub circles:** number of members = number of rounds; contribution per round; round frequency; **payout order method** (`FIXED_ORDER`, `LOTTERY_EACH_ROUND`, `BIDDING` where the winner accepts a discount shared by the others); SACCO fee %; rules for members who have already received the pot (they must keep contributing; guarantor or pledge required as configured).
- **Solidarity groups** for group loans: minimum and maximum members, group savings requirement (e.g. 10% of each loan held as group pledge), rule that no new loans are issued while any member is in arrears (configurable).

## 7. Conditions (no-code rules)

A condition is built in the UI as a tree of `field operator value` clauses joined by `AND` / `OR`.

- **Attribute catalog** (whitelisted, typed, tenant-safe): member age, sex, category, branch, employer, membership months, salary, savings balance per product, months of consecutive contribution, active loan count, outstanding loan total, max DPD in last 12 months, number of dependants, group membership, custom member fields.
- **Operators:** `=`, `≠`, `<`, `≤`, `>`, `≥`, `in`, `not in`, `between`, `is empty`.
- **Uses:** eligibility rules, rate tiers ("staff members 11%, others 13%"), fee waivers, approval routing ("loans above 200,000 or to members with past DPD > 30 go to committee"), notification triggers.
- Evaluated by a safe interpreter — no scripts, no code execution, no SQL from users.
- **Custom member fields:** tenants can add extra member fields (text, number, date, list) that become available in conditions and forms without code.

## 8. Technical design

### 8.1 Part contract (C#)

```csharp
public interface IProductPart
{
    string Code { get; }                 // "SCHEDULE.BALLOON"
    int Version { get; }                 // behaviour version
    ProductKind Kind { get; }            // Saving | Loan
    string Slot { get; }                 // "ScheduleShape"
    Type SettingsType { get; }           // e.g. BalloonSettings record
    IReadOnlyList<string> GlEvents { get; }
    CompatibilityRules Compatibility { get; }
    ValidationResult Validate(object settings, ProductDraft draft);
}

public interface IScheduleShapePart : IProductPart
{
    LoanSchedule Generate(ScheduleRequest request, object settings);
}
// similar typed interfaces per slot: IWithdrawalPart, IContributionPart, IReturnPart, IEligibilityRulePart, ...
```

- Parts are registered in DI and discovered by `IPartRegistry`.
- The API publishes the catalog at `GET /api/v1/product-catalog/parts` with each part's **JSON Schema** (generated from the settings record), UI hints and translations. The frontend renders settings forms from this schema, so a new parameter or new part needs **no frontend code**.
- Product versions store, per slot: `part_code`, `part_version`, `settings jsonb` (validated), plus typed columns for values that are queried or reported (amount limits, term limits, status).
- **Part versions:** a change to a part's behaviour creates a new part version. Existing products stay on the version they were approved with until a new product version is approved, so past contracts always calculate the same way.
- **Pinning (ADR-022):** every account and loan pins its product version, part versions and a snapshot of its negotiated settings. Parameters meant to follow later versions are marked floating explicitly. Moving existing accounts to a new version is a separate, audited, simulated conversion with maker-checker. Versions go Draft → Proof (simulated) → Published; a published version is immutable; each setting may declare min / default / max for per-account negotiation.
- **Feature flags:** the platform can enable or disable parts per tenant (for example interest-free parts only for tenants that want them).

### 8.2 Engine services

| Service | Role |
|---|---|
| `IPartRegistry` | Lists parts, schemas, compatibility |
| `IProductComposer` | Builds a runnable product from a version's slots and settings |
| `IProductValidator` | Schema, compatibility, GL completeness |
| `IProductSimulator` | Runs scenarios without posting (schedules, interest, journals preview) |
| `IConditionEvaluator` | Evaluates condition trees against the attribute catalog |
| `IAttributeCatalog` | Registry of attributes available to conditions (including custom fields) |

Domain services (interest, schedules, eligibility, guarantees, withdrawal checks) **always** call the composed product's parts — never `switch` on product codes or template names.

## 9. When code *is* needed: adding a new part

Rare. Follow these steps, and the new behaviour then becomes configuration for every tenant:

1. Describe the behaviour and its formulas in [03 Business Rules](03-business-rules.md) and its settings in this doc.
2. Create the settings record and validator.
3. Implement the part interface; register it.
4. Declare GL events and add them to the CoA template.
5. Write tests: formula examples, property tests, simulator scenario, compatibility rules.
6. Add translations for labels and help (`en`, `am`).
7. Ship behind a feature flag; enable per tenant.

No existing product, template or contract changes. See the `product-engine` Claude skill.

## 10. Examples: new products, zero code

| Need | How it's configured |
|---|---|
| Coffee farmers repay only after harvest (Tir–Megabit) | Template "Seasonal agricultural loan", `SCHEDULE.SEASONAL` with months Tir, Yekatit, Megabit, interest capitalized in non-payment months |
| A 10-person Iqub, 1,000 ETB monthly, lottery order, 2% fee | Group "Iqub circle" + template "Iqub", `CONTRIBUTION.ROTATING` (1,000, monthly), payout `LOTTERY_EACH_ROUND`, fee 2% |
| Women's solidarity group loans, weekly repayment | Template "Group loan", group min 5 max 10, `GROUP_GUARANTEE` 10%, weekly frequency |
| Lower rate for staff of one employer | Rate tier with condition `employer = "Ethio Telecom"` |
| Vehicle loan paid directly to the dealer, 30% balloon | Template "Vehicle loan", `TO_THIRD_PARTY`, `SCHEDULE.BALLOON` 30%, collateral + insurance |
| Interest-free asset financing | Template "Murabaha", markup 12%, late fee to charity fund |
| Holiday goal saving with a bonus if no withdrawals | Template "Goal saving", `RETURN.LOYALTY_BONUS` +1% |
