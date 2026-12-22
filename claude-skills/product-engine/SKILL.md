---
name: product-engine
description: How saving and loan products are composed from parts, slots, templates, conditions and custom fields in this project, how to satisfy a new product request by configuration only, and the recipe for adding a new part when no existing part covers a behaviour. Use for any request about new or changed products, templates, schedule shapes, Iqub, group loans, interest-free products, eligibility conditions or the product simulator.
---

# Product engine

Design: `docs/11-product-engine.md`. Formulas: `docs/03-business-rules.md` §3 and §10–12. Decision: ADR-013.

## First question for any product request

**Can it be done with configuration?** Walk through the slots and map the request to existing parts, templates and conditions. Write the mapping out (slot → part → settings) and show it. Only if a behaviour is genuinely missing, propose a new part — and say exactly which behaviour no part covers.

Examples that are configuration only: new loan or saving products, different rates per member group, seasonal or balloon repayment, Iqub circles, group loans, Murabaha, fee waivers, new eligibility rules built with the condition builder, extra member fields.

## Concepts

- **Slot:** fixed place in a product (Saving: Ownership, Contribution, Withdrawal, Return, Term, LoanLink, Penalties[]. Loan: Borrower, Pricing, InterestMethod, ScheduleShape, Frequency, Disbursement, Security[], Eligibility[], Fees[], Penalties[], Allocation, Special[]).
- **Part:** behaviour in code, identified by `Code` (e.g. `SCHEDULE.BALLOON`) and `Version`, with a typed settings record, JSON Schema, compatibility rules, GL events and UI hints.
- **Template:** data preset of parts + defaults + locked fields.
- **Product version:** slot → `part_code`, `part_version`, `settings jsonb` (validated), plus typed columns for queried values.
- **Condition:** JSON expression tree over the whitelisted attribute catalog; evaluated by `IConditionEvaluator` (no scripts).

## Hard rules

- Domain services call the composed parts (`IProductComposer`). **Never** `switch`/`if` on product codes, template names, tenant codes or part codes outside the registry.
- A part's behaviour never changes in place once released. Changes = new part version; existing product versions keep their part version.
- Part settings are validated against the schema **and** by the part's `Validate` (cross-field and compatibility).
- Every GL event a part emits must be mapped before a product can be activated.
- Interest-free parts (`MURABAHA`, `QARD_HASAN`, `PROFIT_SHARE`) never accrue time-based interest; late charges go to the charity fund GL event.
- Settings forms are generated from the schema by `SchemaForm` — do not hand-build a product settings form for a part.

## Recipe: adding a new part

1. **Docs:** add the behaviour and formulas to `docs/03-business-rules.md` (with a worked example) and the part to the catalog tables in `docs/11-product-engine.md`. Add any open policy questions to `docs/09-open-questions.md`.
2. **Settings record** in `Sacco.Domain/ProductEngine/Parts/<Slot>/<Name>Settings.cs` — immutable record, decimals for money/rates, enums as strings, XML docs (they become schema descriptions).
3. **Validator** (FluentValidation) for ranges and cross-field rules.
4. **Part class** implementing the slot interface (`IScheduleShapePart`, `IWithdrawalPart`, …) with `Code`, `Version = 1`, `Slot`, `GlEvents`, `Compatibility`.
5. **Register** it in the part registry module (DI); add UI hints and translation keys (`productEngine.parts.<code>.<field>.label/help`) in `en` and `am`.
6. **GL events:** add codes to the CoA template seed and `docs/02-master-data.md §12`.
7. **Tests:** worked example as a fixed test; property tests (e.g. schedules end at 0, Σ principal = P); validation tests; compatibility tests; simulator scenario test; journal balance assertions.
8. **Feature flag:** ship disabled; enable per tenant via `part_feature_flags`.
9. **Template (optional):** add a default template that uses the part (data seed, not code).

The frontend needs **no change**: the part appears with its generated form once registered.

## Simulator

`IProductSimulator.Run(productVersionDraft, scenario)` must:
- use exactly the same domain code paths as real processing (no duplicate formulas);
- never write to journals or balances (use an in-memory posting sink);
- return schedules, accruals, fees, penalties and a journal preview.

Add a simulator test for each new part.

## Checklist before finishing

- [ ] Request mapped to configuration first; new part only if needed
- [ ] No product-specific branches anywhere
- [ ] Part versioned, registered, translated, feature-flagged
- [ ] Schema + validator + compatibility rules
- [ ] GL events seeded and mapped in tests
- [ ] Worked example, property, simulator and isolation tests green
- [ ] Docs 03 and 11 updated
