---
name: master-data
description: How to add or change configurable master data in this project — products, interest rate tables, fees, penalties, guarantor and approval rules — with effective-dated versions, maker-checker approval, validation, audit, API and admin UI. Use whenever a rule or parameter should be configurable instead of hard-coded.
---

# Master data

Parameters are listed in `docs/02-master-data.md`; versioning design in `docs/04-architecture.md §6` and ADR-007.

**Products are composed of parts** (`docs/11-product-engine.md`, `product-engine` skill). A new setting for a product behaviour usually belongs in a **part's settings record** (its JSON Schema drives the UI automatically), not as a new column. Use typed version columns only for values that are queried, reported or shared by all parts (limits, status, effective dates).

## Pattern: header + versions

- **Header** (`loan_products`): `Id`, `TenantId`, `Code` (immutable after first use), `Status`, type discriminator.
- **Version** (`loan_product_versions`): every parameter, plus `VersionNo`, `EffectiveFrom`, `EffectiveTo` (nullable = open-ended), `Status` (Draft, PendingApproval, Active, Superseded, Rejected), `CreatedBy`, `ApprovedBy`, `ApprovedAt`.
- Exclusion constraint (needs `btree_gist`): no overlapping **Active** versions per product.
- Bilingual display fields: `NameEn`, `NameAm`, `DescriptionEn`, `DescriptionAm`.

## Adding a new parameter — checklist

1. Add it to `docs/02-master-data.md` (name, type, example, notes) and, if it drives a formula, to `docs/03-business-rules.md`.
2. Add the column to the **version** entity (typed column if used in calculations or queries; validated `jsonb` only for rarely-used, display-only groups). Give it a safe default for existing versions in the migration.
3. Validation (FluentValidation): type, range, cross-field (`Min ≤ Max`, required-if), and references exist and are active in the same tenant.
4. Domain: read it through `IMasterDataResolver.Get<T>(productId, onDate)` — never cache across dates without the version in the key.
5. API: include it in the version DTO (money and rates as strings), the create/update-draft commands and the OpenAPI schema.
6. UI: for part settings, nothing to build — `SchemaForm` renders the field from the schema; add the label/help translation keys in `en` and `am`. For typed columns, add the field to the product form section and the version diff view.
7. Tests: validation tests, resolver test across a version boundary, and the business rule tests using the new parameter.

## Change workflow (maker-checker)

1. Maker creates a **Draft** version (copy of the current one) and edits it; sets `EffectiveFrom` (≥ business date unless the user has `masterdata.backdate`).
2. Submit → `PendingApproval`; creates a `change_requests` row; draft is now read-only.
3. Checker (different user, with `masterdata.approve`) sees a **diff** against the current version and an **impact preview** (accounts/loans affected from the effective date); approves, rejects or returns.
4. On approve, in one transaction: the previous Active version's `EffectiveTo` = new `EffectiveFrom − 1 day` (it becomes Superseded from that date), the new version becomes Active, audit entries are written.
5. A version that has been used in any posted calculation can never be edited or deleted.

## Contract terms fixed at opening

**Every account and loan pins** `product_version_id`, the part versions and a `settings_snapshot` of its negotiated settings (ADR-022). Read contract terms from the pin, not from the latest product version.

- A parameter may be declared **floating** (follows later versions, e.g. a tenant-wide savings rate or a fee table) — explicitly, per parameter, in `docs/02-master-data.md`. Everything else stays as opened.
- Moving existing accounts to a new version is a **product conversion**: selected accounts, a simulation of the effect, maker-checker approval, audit — never a side effect of publishing.
- Versions go **Draft → Proof (simulated and reviewed) → Published**; published versions are immutable.
- Settings that can be negotiated per account declare min / default / max; the account stores its negotiated value in the snapshot.

## Seeding and templates

- New tenants get defaults from `master_templates`. When you add a parameter, update the template seed with a sensible default.
- Reference lists (`reference_items`) use `ListCode` + `Code`; add new list codes as constants, not free strings scattered in code.

## Don'ts

- Don't add `if (tenant.Code == "X")` or any tenant-specific branch — make it a parameter.
- Don't read master data tables directly from other modules — go through the resolver/service.
- Don't let a UI save bypass the draft/approval flow, even for admins.
