# 01 — Requirements Specification

**Product:** Multi-tenant SACCO Core System (Ethiopia)
**Status:** Draft v0.1 (2026-11-29)
**Related:** [02 Master Data](02-master-data.md) · [03 Business Rules](03-business-rules.md) · [04 Architecture](04-architecture.md) · [11 Product Engine](11-product-engine.md) · [12 Member Portal](12-member-portal.md) · [13 API Design](13-api-design.md) · [09 Open Questions](09-open-questions.md)

---

## 1. Purpose and scope

The system lets several Savings and Credit Cooperatives (SACCOs) in Ethiopia run on one platform. Each SACCO is a **tenant** whose data, configuration and users are fully isolated from the others.

The system covers the full member lifecycle: joining, compulsory (blocked) and voluntary savings, share capital, loans with guarantors and collateral, repayment, accounting, reporting and exit.

A core goal is that **every product and rule is configurable through master data**, without code changes — including new *kinds* of saving and loan products, built from a catalog of configurable parts ([11 Product Engine](11-product-engine.md)). Ethiopian SACCOs set their own rates and loan rules in their bylaws, so the system must not hard-code any of them.

Members get a **web portal** to see their own accounts and history. The API is designed from day one so that a **mobile app** can be added later on the same Member API without backend changes ([13 API Design](13-api-design.md)).

### 1.1 In scope (Release 1)
- Tenant onboarding and per-tenant configuration
- Master data for products, rates, fees, penalties, guarantor rules, approval rules and GL mapping
- **Product engine:** parts catalog, templates, no-code conditions and product simulator, so new products and new product kinds need no code
- Membership and KYC
- Share capital
- Blocked (compulsory) saving and voluntary saving, plus fixed, recurring, goal, joint, minor and group savings
- Iqub-style rotating savings and group loans with joint liability
- Loans with all schedule shapes (regular, balloon, step, interest-only, bullet, seasonal, custom, manual), guarantors and collateral
- Interest-free products (Murabaha, Qard Hasan, profit-share savings)
- **Member portal (web, view-only):** balances, history, statements, loans, schedules, guarantees
- Teller transactions and cash management
- Payroll check-off (employer salary deduction)
- Double-entry accounting and financial statements
- Batch jobs (interest, penalties, dormancy, period close)
- Reporting, audit trail, roles and permissions
- English and Amharic UI, Ethiopian and Gregorian calendar display

### 1.2 Later releases
- Mobile app for members (then for field staff), built on the existing Member and Staff APIs
- Portal self-service actions: online loan application, guarantor consent, change requests, payments
- USSD channel
- SMS notifications and SMS OTP (no SMS in Release 1)
- Mobile money and bank integrations (Telebirr, CBE Birr, M-Pesa Ethiopia, bank APIs)
- Fayda national ID verification
- Revolving credit lines
- Microinsurance products
- Investment module (if the new cooperatives proclamation applies; see [09 Open Questions](09-open-questions.md))
- Governance (elections, general assembly voting, committee minutes)

### 1.3 Out of scope
- Running as a bank or MFI under National Bank of Ethiopia licensing
- Payroll processing for employers (the system only receives deduction files)
- Docker or container-based deployment (decision [ADR-004](08-decisions.md))
- SACCO unions (federations) as tenants that lend to member SACCOs (decided 2026-11-29)
- Platform billing (plans, invoices, payment tracking for SACCO customers): licences and set-up fees are invoiced outside the system (decided 2026-11-29)

---

## 2. Users and roles

Roles are configurable per tenant. These are the defaults.

| Role | Level | Main responsibilities |
|---|---|---|
| Platform Super Admin | Platform | Create and suspend tenants, manage platform settings, view platform health. **No access to tenant financial data by default**; access must be granted and is audited. |
| Platform Support | Platform | Time-limited, audited access to a tenant when the tenant grants it |
| Tenant Admin | Tenant | Users, roles, branches, tenant settings |
| Manager | Tenant | Approvals, overrides, reports, period close |
| Master Data Officer | Tenant | Create and change products, rates, fees (maker) |
| Loan Officer | Tenant | Loan applications, appraisal, guarantor capture, follow-up |
| Credit Committee Member | Tenant | Vote on and approve loans within limits |
| Teller / Cashier | Tenant | Deposits, withdrawals, repayments, cash drawer |
| Accountant | Tenant | Journals, reconciliation, financial statements, period close |
| Auditor | Tenant | Read-only access to everything, including the audit trail |
| Member | Tenant | Member portal: view own accounts, history, statements, loans and guarantees (Release 1); apply online and accept guarantees (later) |
| Employer Liaison | Tenant | (Optional) Upload and reconcile payroll deduction files |

**Segregation of duties:** the same user must not both create (maker) and approve (checker) the same record. This is enforced by the system.

---

## 3. Functional requirements

IDs use the format `FR-<MODULE>-<NNN>`. Priority: **M** = must (Release 1), **S** = should, **C** = could (later).

### 3.1 Tenancy and platform (TEN)

| ID | Requirement | Priority |
|---|---|---|
| FR-TEN-001 | Platform admin can create a tenant with name, legal name, registration number, registering authority (federal or regional), region, address, logo, contact, default language and status. | M |
| FR-TEN-002 | Creating a tenant seeds default master data from a template: chart of accounts, roles, transaction types, fee types and holiday calendar. The tenant can edit everything afterwards. | M |
| FR-TEN-003 | Each tenant has settings: base currency (ETB), display calendar (Ethiopian or Gregorian), fiscal year start, rounding rule, day-count basis, number formats and working days. | M |
| FR-TEN-004 | Tenant status can be Active, Suspended or Closed. Suspended tenants cannot log in or post transactions; data is kept. | M |
| FR-TEN-005 | No user, API call, report, export or background job can read or change another tenant's data. Isolation is enforced in the application **and** in the database (row-level security). | M |
| FR-TEN-006 | A tenant can have one or more branches. Users, members, cash drawers and transactions belong to a branch. | M |
| FR-TEN-007 | Tenant can export all its data (members, accounts, transactions, GL) in a documented format. | S |
| FR-TEN-008 | Optional per-tenant subdomain or login code for branding the login page. | C |

### 3.2 Master data and configuration (MD)

Full field lists are in [02 Master Data](02-master-data.md).

| ID | Requirement | Priority |
|---|---|---|
| FR-MD-001 | Configure saving products of any kind from templates and parts (blocked, voluntary, fixed, recurring, goal, joint, minor, group, rotating), with all rules as parameters. See §3.16. | M |
| FR-MD-002 | Configure share products: par value, minimum and maximum shares, transfer and refund rules. | M |
| FR-MD-003 | Configure loan products of any kind from templates and parts: borrower type, pricing, interest method, schedule shape, frequency, disbursement, security, eligibility, fees, penalties, approval levels. See §3.16. | M |
| FR-MD-004 | Interest rates are **effective-dated**. A rate change applies from its effective date and never rewrites past calculations. Full rate history is kept. | M |
| FR-MD-005 | Support tiered rates (by balance band or term band). | S |
| FR-MD-006 | Configure fee types: fixed or percentage, minimum and maximum, when charged, and the GL account. | M |
| FR-MD-007 | Configure penalty rules: missed contribution, overdue loan installment, early withdrawal, early loan settlement. | M |
| FR-MD-008 | Configure guarantor rules per loan product. | M |
| FR-MD-009 | Configure the approval matrix: which roles or committee must approve which actions, by amount band. | M |
| FR-MD-010 | Configure the chart of accounts and map each product and transaction type to GL accounts. | M |
| FR-MD-011 | Configure member categories, KYC document types, relationship types, employers, loan purposes and collateral types. | M |
| FR-MD-012 | Configure the holiday calendar; due dates falling on holidays or non-working days shift according to a configured rule. | M |
| FR-MD-013 | Configure number sequences (member number, account number, loan number, receipt number) per tenant and optionally per branch. | M |
| FR-MD-014 | Configure delinquency buckets and provisioning percentages. | M |
| FR-MD-015 | Configure notification templates (SMS and email) in English and Amharic. | S |
| FR-MD-016 | Every master data change goes through maker-checker approval and is recorded in the audit trail with before and after values. | M |
| FR-MD-017 | Products have a status (Draft, Active, Suspended, Retired). Retired products cannot be opened but existing accounts keep working. | M |
| FR-MD-018 | A product change that affects existing accounts (for example a new rate) shows an impact preview (how many accounts, from which date) before approval. | S |
| FR-MD-019 | Master data can be copied from another product, and products can be exported and imported between tenants as templates (platform admin only). | C |

### 3.3 Membership and KYC (MEM)

| ID | Requirement | Priority |
|---|---|---|
| FR-MEM-001 | Register an individual member: full name (first, father's, grandfather's name), name in Amharic, sex, date of birth, marital status, national ID (Fayda) or Kebele ID, phone, email, address (region, zone, woreda, kebele, house number), occupation, employer, salary, photo and signature. | M |
| FR-MEM-002 | Register group or institutional members (if the bylaws allow), with authorized signatories. | S |
| FR-MEM-003 | Capture next of kin and beneficiaries with relationship and share percentage. Percentages must total 100%. | M |
| FR-MEM-004 | Upload KYC documents by configured document type, with expiry dates and alerts. | M |
| FR-MEM-005 | Detect possible duplicates by ID number, phone and name and date of birth before saving. | M |
| FR-MEM-006 | Membership application workflow: Applied → Approved → Active, with registration fee and minimum share purchase required before activation. | M |
| FR-MEM-007 | Member statuses: Applicant, Active, Dormant, Suspended, Deceased, Exit-in-progress, Exited. Allowed transactions depend on status. | M |
| FR-MEM-008 | Member exit: calculate the settlement (savings + shares + interest − loans − fees), check active guarantees, apply the notice period and pay out. | M |
| FR-MEM-009 | Deceased member processing: freeze accounts, settle loans per policy (for example from insurance or savings), pay beneficiaries. | M |
| FR-MEM-010 | Member 360° view: profile, all accounts, loans, guarantees given and received, transactions, documents and audit history. | M |
| FR-MEM-011 | Change of employer, salary or contact details is maker-checker controlled and audited. | M |

### 3.4 Share capital (SHR)

| ID | Requirement | Priority |
|---|---|---|
| FR-SHR-001 | Buy shares in whole units at the configured par value; enforce minimum and maximum holdings. | M |
| FR-SHR-002 | Allow buying shares by instalments if configured. | S |
| FR-SHR-003 | Transfer shares between members if the bylaws allow, with approval. | S |
| FR-SHR-004 | Refund shares only on exit (or as configured). | M |
| FR-SHR-005 | Share certificate or statement printing. | S |
| FR-SHR-006 | Dividends: calculate per member on share capital (by year-end balance or weighted average, as configured) from the approved surplus allocation, and pay to an account or as cash. Withholding tax handled as configured. | M |

### 3.5 Savings (SAV)

Two primary saving types are required, plus optional ones.

**Blocked (compulsory) saving**

| ID | Requirement | Priority |
|---|---|---|
| FR-SAV-001 | Each active member automatically has one blocked saving account per configured compulsory product. | M |
| FR-SAV-002 | The member has a required contribution (fixed amount, or percentage of salary, per configured frequency). The member's contribution amount can be changed with approval, within product limits. | M |
| FR-SAV-003 | Track contribution arrears: expected vs received per period. Show months in arrears. | M |
| FR-SAV-004 | Apply the configured penalty for missed or late contributions. | M |
| FR-SAV-005 | Withdrawals are blocked except on exit, or as configured partial release (for example above a minimum, after N years, or a percentage per year). | M |
| FR-SAV-006 | Blocked savings can be **pledged** as loan security for the member's own loan and as guarantee for other members' loans. Pledged amounts are locked. | M |
| FR-SAV-007 | Blocked savings count toward loan eligibility according to the loan product rules. | M |

**Voluntary saving**

| ID | Requirement | Priority |
|---|---|---|
| FR-SAV-010 | Members can open one or more voluntary accounts per product, if allowed. | M |
| FR-SAV-011 | Deposit any amount at any time (subject to minimum deposit). | M |
| FR-SAV-012 | Withdraw subject to minimum balance, maximum per transaction, maximum per day or month, notice period and withdrawal fee rules. | M |
| FR-SAV-013 | Optionally allow voluntary savings to be pledged or counted toward loan eligibility (configurable weight). | S |

**Fixed-term and goal savings (optional products)**

| ID | Requirement | Priority |
|---|---|---|
| FR-SAV-020 | Fixed-term deposit: amount, term, rate fixed at opening, maturity instruction (pay out, roll over, transfer). Early break penalty. | S |
| FR-SAV-021 | Goal saving (school fees, holiday, housing): target amount and date, locked until goal or date. | C |
| FR-SAV-022 | Child or youth saving with guardian as signatory. | C |

**Common to all savings**

| ID | Requirement | Priority |
|---|---|---|
| FR-SAV-030 | Interest (or profit share for interest-free products) accrues and posts according to product configuration. | M |
| FR-SAV-031 | Account states: Pending, Active, Dormant, Frozen, Closed. Dormancy after the configured inactive period. | M |
| FR-SAV-032 | Holds and freezes: manual holds (with reason and expiry), legal freezes, and system locks for pledges. Available balance = ledger balance − holds − pledges − minimum balance. | M |
| FR-SAV-033 | Statements and passbook printing for any date range, in either calendar. | M |
| FR-SAV-034 | Standing instructions: automatic transfer from voluntary to blocked saving or to a loan repayment. | S |
| FR-SAV-035 | Withholding tax on interest, if configured. | S |

### 3.6 Loans (LN)

| ID | Requirement | Priority |
|---|---|---|
| FR-LN-001 | Loan application: product, amount, term, purpose, repayment source (salary, business, other), guarantors, collateral, documents. | M |
| FR-LN-002 | **Eligibility check** on application, showing each rule as pass or fail: membership age, saving months, contribution arrears, existing loans, savings ratio or multiplier, repayment capacity, product limits. | M |
| FR-LN-003 | **Maximum loan calculator** showing the binding constraint (savings, capacity, product max or guarantor cover). | M |
| FR-LN-004 | Appraisal: officer records income, expenses, business information and recommendation. | M |
| FR-LN-005 | Approval routing per the approval matrix (officer, manager, credit committee with quorum and voting). Approvers can approve, reject, return for changes or approve a lower amount. | M |
| FR-LN-006 | Loan agreement and repayment schedule generation (PDF) before disbursement. | M |
| FR-LN-007 | Disbursement: to a voluntary account, cash or bank transfer, with fees deducted or capitalized as configured. Partial (tranche) disbursement if allowed. | M |
| FR-LN-008 | Interest methods: flat, declining (reducing) balance with equal installments, declining balance with equal principal, daily on outstanding. Interest-free pricing: Murabaha (cost-plus) and Qard Hasan. Schedule shapes: regular, balloon, step, interest-only then amortize, bullet, seasonal, custom pattern, manual ([03 §10](03-business-rules.md#10-schedule-shapes)). | M |
| FR-LN-009 | Repayment frequency: monthly (default), weekly, bi-weekly, quarterly, bullet. Grace period on principal and/or interest. | M |
| FR-LN-010 | Repayments from cash, transfer, payroll deduction or standing instruction. Allocation order configurable (default: penalty → fees → interest → principal). | M |
| FR-LN-011 | Prepayment and early settlement: reduce term or reduce installment; early settlement fee if configured. | M |
| FR-LN-012 | Top-up and refinancing: new loan settles the old one, with eligibility re-checked. | S |
| FR-LN-013 | Rescheduling and restructuring with approval, keeping the original schedule history. | M |
| FR-LN-014 | Penalty on overdue installments according to the product rule, after grace days. | M |
| FR-LN-015 | Delinquency: days past due, aging bucket, portfolio at risk (PAR), provisioning. | M |
| FR-LN-016 | Write-off with approval; recoveries after write-off. | M |
| FR-LN-017 | Loan statuses: Draft, Submitted, Under Appraisal, Pending Approval, Approved, Rejected, Disbursed (Active), In Arrears, Restructured, Closed, Written Off. | M |
| FR-LN-018 | Collections follow-up: reminders, call notes, promise-to-pay, guarantor notification. | S |
| FR-LN-019 | Loan offset from savings on exit or default, per policy. | M |

### 3.7 Guarantors and collateral (GRT)

Detailed calculations are in [03 Business Rules §4](03-business-rules.md#4-guarantors).

| ID | Requirement | Priority |
|---|---|---|
| FR-GRT-001 | Add one or more member guarantors to a loan application, each with a guaranteed amount. | M |
| FR-GRT-002 | Validate each guarantor against the product rules: active member, minimum membership age, no arrears, not already over their guarantee capacity, not over the maximum number of loans guaranteed, not the borrower (unless self-guarantee is allowed). | M |
| FR-GRT-003 | Show each guarantor's **guarantee capacity**: eligible savings × factor − existing guarantee exposure. | M |
| FR-GRT-004 | Guarantor consent: record acceptance (signature, date, or later via OTP or the member portal). A guarantor can decline. | M |
| FR-GRT-005 | On disbursement, **lock** the guaranteed amount on the guarantor's blocked savings (pledge). | M |
| FR-GRT-006 | **Release** guarantee locks as the loan is repaid (pro-rata or only on full settlement, as configured). | M |
| FR-GRT-007 | Guarantor replacement: substitute a guarantor with approval (for example when a guarantor wants to exit). | M |
| FR-GRT-008 | A member cannot exit while their guarantees are active, unless replaced or the loan is settled. | M |
| FR-GRT-009 | On borrower default (configured days past due), notify guarantors, then recover: borrower's own savings first, then guarantors pro-rata to their guaranteed amounts, as configured. | M |
| FR-GRT-010 | Amounts recovered from a guarantor are recorded as a receivable from the borrower (or converted into a loan to the guarantor, as configured), so the guarantor can be repaid if the borrower later pays. | S |
| FR-GRT-011 | Guarantees view per member: guarantees given (exposure, status of those loans) and guarantees received. | M |
| FR-GRT-012 | Non-member guarantees: employer guarantee, salary assignment letter. | S |
| FR-GRT-013 | Collateral register: type (title deed, vehicle libre, fixed deposit, salary assignment, other), value, valuation date, insurance, document scans, lien status, release on settlement. | M |
| FR-GRT-014 | Collateral coverage check against the product's required coverage ratio. | S |

### 3.8 Transactions, teller and cash (TXN)

| ID | Requirement | Priority |
|---|---|---|
| FR-TXN-001 | Teller deposits, withdrawals, loan repayments, share purchases and fee payments with printed receipts. | M |
| FR-TXN-002 | Transfers between a member's accounts and between members (if allowed). | M |
| FR-TXN-003 | Cash drawer per teller: opening float, cash in and out, vault transfers, end-of-day count with denomination breakdown, over/short posting. | M |
| FR-TXN-004 | Transaction approval above configured limits (maker-checker). | M |
| FR-TXN-005 | Reversal of a posted transaction creates a reversing entry; the original is never edited or deleted. Reversal requires a reason and approval. | M |
| FR-TXN-006 | Back-dated transactions only within an open period and with permission. | M |
| FR-TXN-007 | Bulk transactions from file upload (for example group deposits). | S |
| FR-TXN-008 | Each transaction has a unique reference and an idempotency key so the same request cannot post twice. | M |
| FR-TXN-009 | Bank deposit slips recorded against a bank GL account, with bank reconciliation. | S |

### 3.9 Payroll check-off (PAY)

| ID | Requirement | Priority |
|---|---|---|
| FR-PAY-001 | Register employers with contact, payroll cycle and remittance account. | M |
| FR-PAY-002 | Generate the monthly **deduction schedule** per employer: each member's contribution, loan installments and other deductions. Export as Excel or CSV. | M |
| FR-PAY-003 | Import the employer's remittance file; match by member number or employee ID; post to accounts. | M |
| FR-PAY-004 | Handle mismatches: under-deduction, over-deduction, unknown employees, terminated employees. Unmatched amounts go to a suspense account for resolution. | M |
| FR-PAY-005 | Allocation priority when the remitted amount is short (configurable, for example loan installment before voluntary saving). | M |
| FR-PAY-006 | Enforce maximum deduction against net salary (configurable percentage) during loan appraisal. | M |

### 3.10 Accounting (ACC)

| ID | Requirement | Priority |
|---|---|---|
| FR-ACC-001 | Per-tenant chart of accounts (assets, liabilities, equity, income, expense), hierarchical, with control accounts for member savings, loans and shares. | M |
| FR-ACC-002 | Every financial event posts a **balanced double-entry journal** automatically, using the product's GL mapping. | M |
| FR-ACC-003 | Journals are immutable once posted. Corrections are made only by reversal or adjustment entries. | M |
| FR-ACC-004 | Manual journal entries with maker-checker. | M |
| FR-ACC-005 | Accounting periods (monthly) with open, soft-close and hard-close states. Posting into closed periods is blocked. | M |
| FR-ACC-006 | Subledger to GL reconciliation report (savings, loans and shares totals must match their control accounts). | M |
| FR-ACC-007 | Accruals: interest payable on savings, interest receivable on loans, as configured (cash or accrual basis). | M |
| FR-ACC-008 | Year-end close: close income and expense to surplus, then surplus allocation (statutory reserve, dividends, other funds) as approved by the general assembly. | M |
| FR-ACC-009 | Financial statements: trial balance, income statement, balance sheet, cash flow, statement of changes in equity. | M |
| FR-ACC-010 | Budgeting and budget vs actual. | C |
| FR-ACC-011 | Fixed asset register and depreciation. | C |

### 3.11 Batch jobs (JOB)

| ID | Requirement | Priority |
|---|---|---|
| FR-JOB-001 | Daily: interest accrual, penalty calculation, delinquency update, dormancy check, hold expiry, standing instructions, maturity processing. | M |
| FR-JOB-002 | Periodic: interest posting (per product frequency), contribution arrears, month-end and year-end processes. | M |
| FR-JOB-003 | Jobs run per tenant, in each tenant's context and business date. | M |
| FR-JOB-004 | Jobs are **idempotent** and restartable: re-running a job for the same date never posts twice. | M |
| FR-JOB-005 | Job dashboard: status, start and end time, records processed, errors, re-run. | M |
| FR-JOB-006 | Business date per tenant (end-of-day moves it forward); transactions use the business date. | M |

### 3.12 Reporting (RPT)

| ID | Requirement | Priority |
|---|---|---|
| FR-RPT-001 | Member: list, new members, exits, KYC expiry, statements, member balances summary. | M |
| FR-RPT-002 | Savings: balances by product, contribution arrears, dormant accounts, interest paid, large transactions. | M |
| FR-RPT-003 | Loans: portfolio by product, disbursements, repayments, arrears aging, PAR 30/60/90, provisioning, maturity profile, top borrowers, guarantor exposure. | M |
| FR-RPT-004 | Liquidity: loan-to-savings and loanable-funds ratios, including the regulatory cap check (see [07 Ethiopia Context](07-ethiopia-context.md)). | M |
| FR-RPT-005 | Accounting: trial balance, GL detail, financial statements, teller cash, suspense. | M |
| FR-RPT-006 | Regulatory and general-assembly reports in the formats required by the Ethiopian Cooperative Commission or regional cooperative bureau (format to be confirmed). | M |
| FR-RPT-007 | Every report filterable by branch, product and date, in either calendar; export to PDF and Excel. | M |
| FR-RPT-008 | Platform-level anonymised metrics across tenants (counts only, no member data). | C |

### 3.13 Notifications (NTF)

| ID | Requirement | Priority |
|---|---|---|
| FR-NTF-001 | Member portal inbox messages on deposit, withdrawal, loan disbursement, due-date reminder, overdue notice, guarantor request and guarantor default notice; printable letters for members without portal access. | M |
| FR-NTF-002 | Templates per tenant in English and Amharic, with placeholders. | M |
| FR-NTF-003 | Delivery log with status and retry. | S |
| FR-NTF-004 | SMS and email channels through the same templates and outbox (later — no SMS in Release 1). | C |

### 3.14 Security and audit (SEC)

| ID | Requirement | Priority |
|---|---|---|
| FR-SEC-001 | Login through our own IAM ([15 IAM](15-iam.md)): passwords per NIST SP 800-63B, progressive throttling and lockout, MFA with authenticator app (TOTP), passkeys and recovery codes; MFA mandatory for platform users and staff with money, approval or IAM permissions. SMS OTP later. | M |
| FR-SEC-002 | Role-based permissions down to action level (for example `loans.approve`), plus amount limits per role. | M |
| FR-SEC-003 | Branch-level data restriction for branch staff. | M |
| FR-SEC-004 | Audit trail for every create, update, approve, reverse, login, export and permission change: who, when, from where (IP), before and after values. Audit records cannot be edited or deleted. | M |
| FR-SEC-005 | Session timeout and forced logout. | M |
| FR-SEC-006 | Sensitive data (ID numbers, phone numbers) masked in lists and exports unless the user has permission. | S |

### 3.17 Identity and access management (IAM)

Our own IAM, specified in [15 IAM](15-iam.md) (ADR-021).

| ID | Requirement | Priority |
|---|---|---|
| FR-IAM-001 | OAuth 2.0 / OpenID Connect authorization server built in-house: discovery, JWKS, PAR, authorize, token, revocation, introspection, userinfo, RP-initiated and back-channel logout. | M |
| FR-IAM-002 | Follow RFC 9700 and the FAPI 2.0 Security Profile: PKCE (S256) always, PAR, exact redirect matching, `iss` in responses, `private_key_jwt` with the assertion audience restricted to the issuer (RFC 10070), DPoP-bound tokens, audience-restricted tokens per API surface. | M |
| FR-IAM-003 | Implicit and password grants are rejected. | M |
| FR-IAM-004 | Refresh tokens for FAPI (confidential) clients are not rotated: they are bound to the client's authentication, have idle and absolute expiry, and are revoked with the session (FAPI 2.0). Rotation with reuse detection only for a public-client profile (none in Release 1). | M |
| FR-IAM-005 | Authentication: passwords/PINs, TOTP, passkeys (WebAuthn), recovery codes, branch activation codes, staff invitations, email reset. | M |
| FR-IAM-006 | Step-up authentication (RFC 9470) for sensitive actions, with configurable thresholds and window. | M |
| FR-IAM-007 | Sessions and devices: list, revoke one or all, idle and absolute timeouts per tenant and actor type. | M |
| FR-IAM-008 | RBAC with a code-defined permission catalog, tenant-defined roles, amount limits, branch and member scope. | M |
| FR-IAM-009 | Segregation-of-duties rules blocking conflicting permissions on the same user. | M |
| FR-IAM-010 | Maker-checker for IAM changes (staff users, roles, MFA reset, support grants). | M |
| FR-IAM-011 | Platform support access only through a tenant-granted, time-limited token exchange with an `act` claim, fully audited. | M |
| FR-IAM-012 | Signing key management: ES256 keys encrypted at rest, scheduled rotation with JWKS overlap, emergency rotation. | M |
| FR-IAM-013 | Security events for all authentication, authorization and token events; visible to tenant admins and (own events) to members. | M |
| FR-IAM-014 | Access review report and automatic disabling of unused staff accounts. | S |
| FR-IAM-015 | Break-glass platform account with alerts on use. | S |
| FR-IAM-016 | Native app support (RFC 8252, device-bound DPoP), SMS OTP and Rich Authorization Requests. | C |


### 3.15 Member portal (POR)

Details in [12 Member Portal](12-member-portal.md). Every portal screen uses only the Member API ([13 API Design](13-api-design.md)).

| ID | Requirement | Priority |
|---|---|---|
| FR-POR-001 | Portal activation at the branch: staff issue a one-time activation code (printed or shown, expires after a set time); the member sets a password or PIN. Self-activation by SMS OTP later. | M |
| FR-POR-002 | Login on the SACCO's portal subdomain with member number or phone + password/PIN; optional authenticator-app (TOTP) second factor; reset through the branch (new activation code) or by email if on file; lockout; session list and revoke. | M |
| FR-POR-003 | Home: savings by type, shares, outstanding loans, next due payment, contribution status, alerts. | M |
| FR-POR-004 | Savings accounts with balances, available and pledged amounts, full transaction history with filters, both calendars. | M |
| FR-POR-005 | Statement PDF download for any account and date range. | M |
| FR-POR-006 | Loans: details, schedule (paid and upcoming), repayment history, guarantors and collateral. | M |
| FR-POR-007 | Guarantees given and received, with the privacy limits in [12 §5](12-member-portal.md#5-privacy-rules). | M |
| FR-POR-008 | Shares and dividends; Iqub circles and group loan status. | M |
| FR-POR-009 | Notifications inbox. | S |
| FR-POR-010 | Profile view and "request a change" note to staff. | S |
| FR-POR-011 | English/Amharic and Ethiopian/Gregorian switch; mobile-first layout; installable as a PWA. | M |
| FR-POR-020 | Online loan application with eligibility check and max-loan calculator. | C |
| FR-POR-021 | Guarantor requests accepted or declined in the portal. | C |
| FR-POR-022 | Deposits and repayments via Telebirr, CBE Birr or M-Pesa Ethiopia. | C |
| FR-POR-023 | Member mobile app with the same features, push notifications and biometric unlock, on the same Member API. | C |
| FR-POR-024 | USSD menu for balance, mini-statement and loan balance. | C |

### 3.16 Product engine (PRD)

Details in [11 Product Engine](11-product-engine.md).

| ID | Requirement | Priority |
|---|---|---|
| FR-PRD-001 | Products are composed of **parts** in fixed **slots**; each part has a settings schema, compatibility rules and GL events. | M |
| FR-PRD-002 | Ship the full saving parts catalog ([11 §3](11-product-engine.md#3-saving-parts-catalog)) and loan parts catalog ([11 §4](11-product-engine.md#4-loan-parts-catalog)). | M |
| FR-PRD-003 | **Templates** (presets of parts and defaults, with optional locked fields) are data: platform templates shared with tenants, and tenant-owned templates. | M |
| FR-PRD-004 | Product settings forms are generated from part schemas, in English and Amharic, so new parts and parameters need no UI code. | M |
| FR-PRD-005 | Validation on submit: schema, part compatibility and complete GL mapping. | M |
| FR-PRD-006 | **Product simulator:** run sample scenarios (schedules, interest, fees, penalties, journal preview) before approval; the checker sees the same results. | M |
| FR-PRD-007 | **No-code conditions** (field–operator–value trees over a whitelisted attribute catalog) for eligibility, rate tiers, fee waivers, approval routing and notifications. | M |
| FR-PRD-008 | Tenant-defined **custom member fields** usable in forms and conditions. | S |
| FR-PRD-009 | **Group register** for Iqub circles, solidarity groups and other groups, with roles and status. | M |
| FR-PRD-010 | Part versions: behaviour changes create a new part version; approved products keep the version they were approved with. | M |
| FR-PRD-011 | Platform feature flags to enable or disable parts per tenant. | M |
| FR-PRD-012 | Domain logic never branches on product codes or template names; all behaviour comes from the composed parts. | M |

---

## 4. Non-functional requirements

| ID | Category | Requirement |
|---|---|---|
| NFR-001 | Isolation | No cross-tenant data access, proven by automated tests on every endpoint and job. Database row-level security as a second layer. |
| NFR-002 | Accuracy | All money as exact decimals (`decimal` in C#, `numeric` in PostgreSQL). No floating point anywhere in money or rate calculations, including the frontend. |
| NFR-003 | Integrity | Every journal balances. Subledgers reconcile to the GL daily; differences raise an alert. |
| NFR-004 | Auditability | Complete, immutable audit trail; history of every master data version. |
| NFR-005 | Performance | Typical screens respond in under 2 seconds on a 2 Mbps connection. Month-end batch for 100,000 accounts per tenant completes within 1 hour (target, to confirm). |
| NFR-006 | Scalability | Target 50 tenants and 500,000 members on one deployment in Release 1 (target, to confirm). |
| NFR-007 | Availability | 99.5% during business hours. Planned maintenance outside business hours. |
| NFR-008 | Backup and recovery | Daily full backup plus continuous WAL archiving. Recovery point ≤ 15 minutes, recovery time ≤ 4 hours. Restores tested quarterly. |
| NFR-009 | Security | HTTPS everywhere, hashed passwords, secrets outside source control, OWASP Top 10 addressed, dependency scanning. |
| NFR-010 | Localization | English and Amharic UI; names and addresses in both scripts; Ethiopian and Gregorian date display and input; ETB formatting. |
| NFR-011 | Low bandwidth | Lightweight pages, server-side pagination, no large client bundles; usable on 3G. |
| NFR-012 | Browser support | Current Chrome, Edge and Firefox; responsive layout down to tablet size. |
| NFR-013 | Deployment | No Docker. Supports both Windows Server (IIS) and Linux (systemd + Nginx), with deployment scripts for both, at an Ethiopian hosting company. |
| NFR-014 | Maintainability | Modular monolith, automated tests for all business rules, OpenAPI contract, documented configuration. |
| NFR-015 | Data protection | Follow Ethiopian personal data protection law (Personal Data Protection Proclamation No. 1321/2024 — to confirm with legal); data and backups hosted in Ethiopia (decided). |
| NFR-016 | Observability | Structured logs, request correlation IDs, health checks, job monitoring, error alerts. |
| NFR-017 | Mobile-ready API | API-first: no business logic in web apps; separate Staff, Member and Platform API surfaces with OAuth 2.0 / OIDC; versioned contracts with CI breaking-change checks; cursor pagination, ETags, idempotency, compression ([13 API Design](13-api-design.md)). |
| NFR-018 | Member data scope | A member can see only their own data; proven by automated member isolation tests on every Member API endpoint. |
| NFR-019 | Extensibility | New products and product kinds covered by the parts catalog are created by configuration only, with no deployment. |
| NFR-020 | IAM compliance | Passes the OpenID Foundation conformance tests for OpenID Connect (Basic and Config OP) and the FAPI 2.0 Security Profile; meets OWASP ASVS 5.0 Level 2 (Level 3 for authentication, session and OAuth requirements); external penetration test before go-live. No custom cryptography. |

---

## 5. Acceptance criteria (Release 1, summary)

1. Two tenants can run side by side, and automated tests prove neither can see the other's data.
2. A Master Data Officer can create a new blocked saving product and a new loan product, with guarantor rules, entirely through the UI, and a manager approves it.
3. A member can join, pay the registration fee, buy shares, make blocked and voluntary savings, apply for a loan with two guarantors, be approved by committee, receive disbursement and repay.
4. Guarantor savings lock on disbursement and release as configured.
5. Month-end interest posts correctly to the cent, matching an independent spreadsheet calculation, and re-running the job does not post again.
6. Payroll deduction file round trip works, including mismatches.
7. Trial balance balances and subledgers reconcile to the GL.
8. All screens and key reports work in English and Amharic, with Ethiopian calendar dates.
9. Without any code change or deployment, a Master Data Officer creates and activates a seasonal agricultural loan, a balloon loan, a group loan with joint liability and a 10-member Iqub, and the simulator results match the worked examples.
10. A member logs in to the portal, sees balances matching the staff view, downloads a statement, and cannot access any other member's data.
11. The Member API OpenAPI document passes the mobile-readiness checklist and the breaking-change check in CI.
