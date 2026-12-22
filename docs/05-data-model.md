# 05 — Data Model (logical)

**Status:** Draft v0.1 (2026-11-29)
**Related:** [02 Master Data](02-master-data.md) · [04 Architecture](04-architecture.md) · [11 Product Engine](11-product-engine.md) · [13 API Design](13-api-design.md)

Conventions:
- PostgreSQL, `snake_case` names, plural table names.
- `id uuid` primary key (UUID v7).
- Every tenant-owned table has `tenant_id uuid not null`, RLS enabled, and composite FKs `(tenant_id, x_id)`.
- Standard columns on mutable tables: `created_at`, `created_by`, `updated_at`, `updated_by`, `row_version` (`xmin`).
- Money `numeric(18,2)`, accruals `numeric(18,6)`, rates `numeric(9,6)`, dates `date`, timestamps `timestamptz`.
- Enums stored as `text` with check constraints (readable, easy to extend).

Legend: **PT** = platform table (no tenant_id) · **T** = tenant table · **V** = effective-dated version table · **A** = append-only

---

## 1. Platform and tenancy

| Table | Type | Key columns |
|---|---|---|
| tenants | PT | id, code, legal_name, display_name_en, display_name_am, registration_no, registering_authority, region, status, created_at |
| tenant_settings | T | tenant_id, base_currency, currency_decimals, display_calendar, schedule_calendar, pagume_rule, fiscal_year_start, rounding_mode, day_count_basis, holiday_shift_rule, accounting_basis, default_language, business_date, wht_interest_rate, wht_dividend_rate, statutory_reserve_rate, loanable_funds_cap_rate |
| branches | T | id, tenant_id, code, name_en, name_am, region, zone, woreda, kebele, phone, status |
| platform_users | PT | id, user_name, email, role, status, is_break_glass (credentials in `iam_credentials`) |
| support_access_grants | T | id, tenant_id, platform_user_id, granted_by, starts_at, ends_at, reason |
| master_templates | PT | id, code, name, payload jsonb (default CoA, roles, lists) |
| regions / zones / woredas | PT | national reference (tenant can extend via a T table) |

## 2. Identity and access

Owned by our IAM ([15 IAM](15-iam.md)); credentials, sessions and OAuth tables are in §14.

| Table | Type | Key columns |
|---|---|---|
| staff_users | T | id, tenant_id, branch_id, user_name, full_name, phone, email, status, mfa_required, failed_count, lockout_end, last_login_at, disabled_at |
| roles | T | id, tenant_id, code, name |
| permissions | PT | code (e.g. `loans.approve`), module, description |
| role_permissions | T | tenant_id, role_id, permission_code, amount_limit |
| staff_user_roles | T | tenant_id, staff_user_id, role_id |

## 3. Master data

| Table | Type | Key columns |
|---|---|---|
| reference_items | T | id, tenant_id, list_code (MEMBER_CATEGORY, DOC_TYPE, …), code, name_en, name_am, sort_order, is_active, attributes jsonb |
| holidays | T | id, tenant_id, date, name_en, name_am, is_recurring |
| employers | T | id, tenant_id, code, name, tin, payroll_cycle, payroll_day, file_format, status |
| share_products | T | id, tenant_id, code, status |
| share_product_versions | V | id, tenant_id, product_id, version_no, effective_from, effective_to, status, par_value, min_shares, max_shares, … (see master data §5) |
| saving_products | T | id, tenant_id, code, saving_type, status |
| saving_product_versions | V | id, tenant_id, product_id, version_no, effective_from, effective_to, status, all parameters from master data §6 |
| interest_rate_tables | T | id, tenant_id, code, tier_basis |
| interest_rate_versions | V | id, tenant_id, rate_table_id, effective_from, effective_to, annual_rate, status |
| interest_rate_tiers | T | id, tenant_id, rate_version_id, from_value, to_value, annual_rate |
| loan_products | T | id, tenant_id, code, pricing_type, status |
| loan_product_versions | V | id, tenant_id, product_id, version_no, effective_from, effective_to, status, limits, pricing, eligibility, penalties, allocation_order, guarantor rules, collateral rules |
| fee_rules | T | id, tenant_id, code, applies_to, trigger, status |
| fee_rule_versions | V | id, tenant_id, fee_rule_id, effective_from, effective_to, basis, value, min_amount, max_amount, waivable, gl_account_id |
| product_fee_links | T | tenant_id, product_type, product_id, fee_rule_id, timing, collection |
| delinquency_profiles | T | id, tenant_id, code |
| delinquency_buckets | T | id, tenant_id, profile_id, code, from_days, to_days, provision_rate |
| approval_rules | T | id, tenant_id, action, product_id null, amount_from, amount_to, approver_type, role_id / committee_id, quorum, sequence, max_days |
| committees / committee_members | T | id, tenant_id, name; committee_id, user_id |
| number_sequences | T | tenant_id, entity, scope_branch_id, pattern, next_value, reset_policy |
| notification_templates | T | id, tenant_id, event, channel, language, body, is_active |
| change_requests | T | id, tenant_id, entity_type, entity_id, version_id, action, status, maker_id, checker_id, submitted_at, decided_at, comment |

## 4. Accounting

| Table | Type | Key columns |
|---|---|---|
| gl_accounts | T | id, tenant_id, code, name_en, name_am, type, parent_id, is_control, posting_allowed, status |
| gl_mappings | T | id, tenant_id, product_type, product_id, event_code, debit_account_id, credit_account_id |
| accounting_periods | T | id, tenant_id, fiscal_year, period_no, start_date, end_date, status (Open, SoftClosed, Closed) |
| journal_entries | A | id, tenant_id, branch_id, entry_no, business_date, value_date, source_type, source_id, description, idempotency_key, reversal_of_id, posted_by, posted_at |
| journal_lines | A | id, tenant_id, journal_entry_id, line_no, gl_account_id, debit, credit, member_id, saving_account_id, loan_id, share_account_id |
| gl_balances | T | tenant_id, gl_account_id, branch_id, period_id, opening, debits, credits, closing |

Constraints: line `debit ≥ 0`, `credit ≥ 0`, exactly one non-zero; entry Σ debit = Σ credit (deferred constraint trigger); unique `(tenant_id, idempotency_key)`; no UPDATE/DELETE grants on `journal_*`.

## 5. Members

| Table | Type | Key columns |
|---|---|---|
| members | T | id, tenant_id, branch_id, member_no, member_type, category_id, first_name, father_name, grandfather_name, full_name_am, sex, date_of_birth, marital_status, phone, email, national_id_type, national_id_no, employer_id, employee_no, gross_salary, net_salary, occupation_id, status, joined_on, exited_on, photo_file_id, signature_file_id |
| member_addresses | T | id, tenant_id, member_id, region_id, zone, woreda, kebele, house_no, is_primary |
| member_relations | T | id, tenant_id, member_id, relation_type, full_name, phone, is_next_of_kin, beneficiary_percent |
| member_documents | T | id, tenant_id, member_id, doc_type_id, file_id, number, issued_on, expires_on, verified_by |
| member_status_history | A | id, tenant_id, member_id, from_status, to_status, reason, changed_by, changed_at |
| member_exits | T | id, tenant_id, member_id, reason_id, requested_on, notice_end_on, settlement_amount, status |
| files | T | id, tenant_id, storage_path, content_type, size, sha256, uploaded_by |

Unique: `(tenant_id, member_no)`, `(tenant_id, national_id_type, national_id_no)`.

## 6. Shares

| Table | Type | Key columns |
|---|---|---|
| share_accounts | T | id, tenant_id, member_id, product_id, account_no, shares_held, amount_paid, status |
| share_transactions | A | id, tenant_id, share_account_id, type (Buy, Transfer, Refund), shares, amount, journal_entry_id |
| dividend_runs | T | id, tenant_id, fiscal_year, rate, basis, status, approved_by |
| dividend_lines | T | id, tenant_id, dividend_run_id, member_id, basis_amount, gross, wht, net, paid_to_account_id |

## 7. Savings

| Table | Type | Key columns |
|---|---|---|
| saving_accounts | T | id, tenant_id, member_id, branch_id, product_id, product_version_id, settings_snapshot jsonb, account_no, status, opened_on, closed_on, last_activity_date, contribution_amount, fixed_rate, maturity_date, target_amount, target_date |
| saving_balances | T | tenant_id, saving_account_id, ledger_balance, pledged_amount, hold_amount, accrued_interest, last_posted_on — updated only by the posting engine |
| saving_transactions | A | id, tenant_id, saving_account_id, business_date, type, amount, direction, balance_after, journal_entry_id, channel, reference |
| saving_holds | T | id, tenant_id, saving_account_id, hold_type (Manual, Legal, Pledge), amount, reason, source_type, source_id, starts_on, ends_on, released_at |
| interest_accruals | A | id, tenant_id, saving_account_id, accrual_date, balance, rate, amount numeric(18,6), posted_in_entry_id |
| contribution_periods | T | id, tenant_id, saving_account_id, period_start, period_end, due_date, expected, received, status (Open, Paid, Arrears, Waived), penalty_charged |
| standing_instructions | T | id, tenant_id, from_account_id, to_type, to_id, amount, frequency, next_run_on, status |
| saving_account_holders | T | tenant_id, saving_account_id, member_id, role (Primary, Joint, Guardian), signing_weight, from_date, to_date |
| recurring_plans | T | id, tenant_id, saving_account_id, installment_amount, frequency, installments_total, installments_paid, missed_count |

## 8. Loans

| Table | Type | Key columns |
|---|---|---|
| loan_applications | T | id, tenant_id, member_id, branch_id, product_id, product_version_id, requested_amount, requested_term, purpose_id, repayment_source, status, eligibility_snapshot jsonb, appraisal jsonb, recommended_amount, submitted_at |
| loan_approvals | A | id, tenant_id, application_id, approval_rule_id, approver_id, decision (Approve, Reject, Return, ApproveLower), amount, comment, decided_at |
| loans | T | id, tenant_id, application_id, member_id, product_id, product_version_id, settings_snapshot jsonb, loan_no, principal, annual_rate, interest_method, term, frequency, disbursed_on, first_due_on, maturity_on, status, days_past_due, bucket_code, restructure_count |
| loan_balances | T | tenant_id, loan_id, principal_outstanding, interest_outstanding, penalty_outstanding, fees_outstanding, accrued_interest, last_repayment_on |
| loan_schedules | T | id, tenant_id, loan_id, schedule_version, is_current, created_reason |
| loan_installments | T | id, tenant_id, schedule_id, installment_no, due_date, principal_due, interest_due, fees_due, principal_paid, interest_paid, fees_paid, penalty_charged, penalty_paid, status |
| loan_transactions | A | id, tenant_id, loan_id, business_date, type (Disburse, Repay, Penalty, Fee, WriteOff, Recovery, Reverse), amount, principal, interest, fees, penalty, journal_entry_id, channel, reference |
| loan_collections_notes | T | id, tenant_id, loan_id, note_type, note, promise_date, promise_amount, created_by |
| loan_tranches | T | id, tenant_id, loan_id, tranche_no, planned_date, amount, conditions, status, disbursed_on, journal_entry_id |
| loan_third_party_payments | T | id, tenant_id, loan_id, payee_name, payee_account, amount, reference, journal_entry_id |
| murabaha_contracts | T | id, tenant_id, loan_id, asset_description, cost_price, markup_rate, markup_amount, sale_price, supplier, delivered_on |

## 9. Guarantees and collateral

| Table | Type | Key columns |
|---|---|---|
| loan_guarantors | T | id, tenant_id, application_id, loan_id, guarantor_member_id, guaranteed_amount, current_lock, capacity_at_request, consent_status (Pending, Accepted, Declined), consent_method, consented_at, status (Active, Released, Replaced, Invoked) |
| guarantee_pledges | T | id, tenant_id, loan_guarantor_id, saving_hold_id, amount |
| guarantee_recoveries | A | id, tenant_id, loan_id, loan_guarantor_id, amount, journal_entry_id, treatment, receivable_id |
| guarantor_receivables | T | id, tenant_id, guarantor_member_id, borrower_member_id, loan_id, amount, repaid, status |
| own_savings_pledges | T | id, tenant_id, loan_id, saving_account_id, saving_hold_id, amount |
| collaterals | T | id, tenant_id, member_id, collateral_type_id, description, reference_no, valuation_amount, valuation_date, valuer, haircut_rate, insured_until, lien_status |
| loan_collaterals | T | tenant_id, loan_id, collateral_id, pledged_value |

## 10. Teller, payroll and payments

| Table | Type | Key columns |
|---|---|---|
| cash_drawers | T | id, tenant_id, branch_id, name, gl_account_id, max_cash |
| teller_sessions | T | id, tenant_id, drawer_id, user_id, business_date, opening_float, closing_count, denominations jsonb, over_short, status |
| payroll_batches | T | id, tenant_id, employer_id, period, type (Schedule, Remittance), status, file_id, total_expected, total_received |
| payroll_lines | T | id, tenant_id, batch_id, member_id, employee_no, expected, received, matched_status, allocation jsonb |
| suspense_items | T | id, tenant_id, source, reference, amount, status, resolved_entry_id |
| payment_transactions (later) | T | id, tenant_id, provider, provider_ref, direction, amount, status, raw_payload jsonb |

## 11. Operations and audit

| Table | Type | Key columns |
|---|---|---|
| audit_log | A | id, tenant_id null, user_id, action, entity_type, entity_id, before jsonb, after jsonb, ip, correlation_id, at |
| job_runs | T | id, tenant_id, job_name, business_date, status (Running, Completed, CompletedWithErrors, Failed), checkpoint, started_at, finished_at, processed, failed, error — unique `(tenant_id, job_name, business_date)` |
| job_run_errors | A | id, tenant_id, job_run_id, entity_type, entity_id, error_code, message, at |
| idempotency_keys | T | tenant_id, key, request_hash, response jsonb, created_at |
| notifications | T | id, tenant_id, member_id, channel, template_id, to, body, status, attempts, sent_at |

## 12. Product engine

| Table | Type | Key columns |
|---|---|---|
| product_parts | PT | code, version, kind, slot, settings_schema jsonb, ui_hints jsonb, gl_events text[], compatibility jsonb, status |
| part_feature_flags | T | tenant_id, part_code, enabled, enabled_by, enabled_at |
| product_templates | T/PT | id, tenant_id null (null = platform template), code, name_en, name_am, kind, slots jsonb (slot → part code + default settings), locked_fields text[], status |
| product_version_parts | V | id, tenant_id, product_kind, product_version_id, slot, position, part_code, part_version, settings jsonb (validated against the part schema) |
| conditions | T | id, tenant_id, code, name, usage, expression jsonb, status |
| custom_field_definitions | T | id, tenant_id, entity (Member, Loan, …), code, label_en, label_am, type, options jsonb, required, visible_in_portal |
| custom_field_values | T | tenant_id, definition_id, entity_id, value jsonb |
| product_simulations | T | id, tenant_id, product_version_id, scenario jsonb, result jsonb, run_by, run_at |
| product_conversions | T | id, tenant_id, from_version_id, to_version_id, scope (accounts selected), simulation_id, maker_id, checker_id, status, executed_at — explicit, audited moves of existing accounts to a new version |

`product_version_parts` belongs to the existing `saving_product_versions` / `loan_product_versions`; typed columns on those version tables keep the values that are queried or reported (limits, status, effective dates).

## 13. Groups and rotating savings

| Table | Type | Key columns |
|---|---|---|
| member_groups | T | id, tenant_id, branch_id, code, name, type (IqubCircle, Solidarity, Women, Other), leader_member_id, meeting_frequency, status |
| member_group_members | T | tenant_id, group_id, member_id, role, joined_on, left_on |
| rotation_cycles | T | id, tenant_id, group_id, product_id, contribution_amount, frequency, rounds, payout_method, fee_rate, start_date, status |
| rotation_rounds | T | id, tenant_id, cycle_id, round_no, due_date, pot_amount, collected_amount, winner_member_id, draw_seed, bid_discount, payout_amount, paid_on, journal_entry_id, status |
| rotation_contributions | T | id, tenant_id, round_id, member_id, expected, received, penalty, status |
| group_loans | T | id, tenant_id, group_id, product_id, total_principal, status |
| group_loan_members | T | tenant_id, group_loan_id, loan_id, member_id, group_pledge_amount, saving_hold_id |

## 14. Portal, identity and IAM

| Table | Type | Key columns |
|---|---|---|
| member_logins | T | id, tenant_id, member_id, login_name, phone, email, status, activated_at, last_login_at, failed_count, lockout_end (credentials in `iam_credentials`) |
| member_devices (later) | T | id, tenant_id, member_id, platform, device_name, public_key, push_token, registered_at, revoked_at |
| iam_credentials | T/PT | id, tenant_id null, actor_type, actor_id, type (Password, Totp, Passkey, RecoveryCode), data (encrypted or hashed), created_at, last_used_at, disabled_at |
| iam_activation_codes | T | id, tenant_id, actor_type, actor_id, code_hash, purpose (Activation, Reset, Invitation), issued_by, expires_at, used_at |
| iam_sessions | T/PT | id (`sid`), tenant_id null, actor_type, actor_id, device_id, acr, amr, auth_time, created_at, last_seen_at, idle_expires_at, absolute_expires_at, revoked_at, revoke_reason |
| iam_devices | T/PT | id, tenant_id null, actor_type, actor_id, cookie_hash, user_agent, first_seen_at, last_seen_at, trusted |
| oauth_clients | PT | id, client_id, name, type, allowed_grants, allowed_resources, allowed_scopes, require_dpop, token_lifetimes jsonb, status |
| oauth_client_keys | PT | client_id, kid, public_jwk jsonb, expires_at, revoked_at |
| oauth_redirect_uris | PT | client_id, uri (exact match), post_logout |
| oauth_par_requests | PT | request_uri_hash, client_id, parameters jsonb, expires_at, used_at |
| oauth_authorization_codes | T/PT | code_hash, client_id, session_id, redirect_uri, code_challenge, dpop_jkt, resource, scope, nonce, expires_at, used_at |
| oauth_refresh_tokens | T/PT | token_hash, family_id, parent_id, client_id, session_id, dpop_jkt, resource, scope, expires_at, rotated_at, revoked_at |
| oauth_signing_keys | PT | kid, alg, public_jwk jsonb, private_key_encrypted, status (Next, Active, Retiring, Retired), activated_at, retired_at |
| oauth_denylist | PT | sid or jti, expires_at, reason |
| sod_rules | T | id, tenant_id, permission_a, permission_b, status |
| security_events | A | id, tenant_id null, actor_type, actor_id, event_type, result, ip, device_id, client_id, details jsonb, at |
| api_client_versions | PT | client_name, min_supported_version, latest_version, message_en, message_am |

## 15. Events and inbox

| Table | Type | Key columns |
|---|---|---|
| outbox_messages | T | id, tenant_id, event_type, payload jsonb, occurred_at, dispatched_at, attempts, error |
| member_inbox | T | id, tenant_id, member_id, title_en, title_am, body_en, body_am, category, created_at, read_at |

## 16. Key relationships

```
tenant ─┬─ branches ─ staff_users
        ├─ products (share / saving / loan) ─ versions ─ rate tables
        ├─ product_templates ─► product versions ─ product_version_parts (slot → part + settings)
        ├─ member_groups ─ member_group_members ─ rotation_cycles ─ rotation_rounds
        ├─ members ─┬─ share_accounts
        │           ├─ member_logins ─ iam_sessions, iam_credentials (portal)
        │           ├─ saving_accounts ─ balances, transactions, holds, contribution_periods
        │           ├─ loan_applications ─ approvals
        │           │      └─ loans ─ schedules ─ installments
        │           │             ├─ loan_guarantors ─ guarantee_pledges ─ saving_holds (of guarantor)
        │           │             ├─ own_savings_pledges ─ saving_holds (of borrower)
        │           │             └─ loan_collaterals ─ collaterals
        │           └─ guarantees given (loan_guarantors.guarantor_member_id)
        └─ gl_accounts ─ journal_entries ─ journal_lines (→ member / account / loan refs)
```
