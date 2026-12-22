# 07 — Ethiopia Context

**Status:** Draft v0.1 (2026-11-29). Regulatory points here come from public sources and need confirmation with the Ethiopian Cooperative Commission (ECC), the relevant regional cooperative bureau, an auditor and a lawyer before go-live. Items marked **(confirm)** are not yet verified.

---

## 1. Legal and regulatory framework

| Item | Notes | Impact on the system |
|---|---|---|
| Cooperative Societies Proclamation No. 985/2016 | Main cooperative law (Federal Negarit Gazette, December 2016). Cooperatives are registered by the federal cooperative agency or by regional bodies. | Store registering authority and registration number per tenant. |
| Ethiopian Cooperative Commission (ECC) | Successor of the Federal Cooperative Agency / Commission; issues directives under the proclamation. | Regulatory reports; directive-driven rules as configurable parameters. |
| Regional cooperative bureaus | Register and supervise many SACCOs at regional level. | Report formats may differ by region **(confirm)**. |
| National Bank of Ethiopia | SACCOs are generally regulated under cooperative law rather than banking law. | No NBE reporting assumed in Release 1 **(confirm)**. |
| ECC financial cooperatives directive (reported February 2024) | Reported to allow non-interest (Sharia-compliant) products; covers microinsurance, in-kind collection of savings, the ratio of internal assets to loans, limits on putting deposits into non-income-generating or long-term investments, and an 80% cap relating loanable savings to total assets. Rates and loan amounts are **not** set centrally. | Interest-free product support (Release 2), liquidity and cap report, configurable cap rate, no hard-coded rates. Get the directive's official text and number **(confirm)**. |
| New Cooperatives Proclamation (reported October 2026) | Reported to allow SACCOs to invest alongside savings and credit, with limits (including a cooperative/investor split and a percentage cap on investment). | Possible investment module; check whether it replaces Proclamation 985/2016 and changes any savings, loan or reporting rule **(confirm)**. |
| Cooperative Audit Implementation Directive No. 978/2023 | ECC audit directive. | Audit trail, auditor role, audit report exports. |
| Cooperative HR Management Directive No. 907/2022 | ECC directive on cooperative staff. | Not core; relevant only if an HR module is added. |
| Labour Proclamation No. 1156/2019 | Governs wage deductions. | Salary deduction cap in loan appraisal (`MaxDeductionPercentOfNetSalary`) **(confirm the legal limit)**. |
| Income Tax Proclamation No. 979/2016 | Taxation of interest and dividends. | Withholding tax on savings interest and dividends, configurable per tenant **(confirm whether and how it applies to cooperative members)**. |
| Personal Data Protection Proclamation No. 1321/2024 | Personal data protection. | Consent, data minimisation, access logging, data location **(confirm requirements)**. |
| Each SACCO's bylaws | Set membership rules, share value, compulsory saving amounts, loan rules, reserve and dividend policy. | All captured as master data per tenant. |

## 2. Sector notes

- Reported sector size (2024): over 8 million members, deposits slightly over 50 billion Birr, loans over 15 billion Birr in a year. Plan for tenants ranging from a few hundred to hundreds of thousands of members.
- Common SACCO types: employee-based (workplace, payroll deduction), community or urban, rural (RuSACCOs), youth and women SACCOs, and SACCO unions (federations of primary SACCOs).
- SACCO unions as lending tenants are **not planned** (decided 2026-11-29).
- Informal savings traditions (Iqub, Idir) shape member expectations; a rotating-savings (Iqub-style) product could be a later feature.

### Example of typical published rules (one youth SACCO)

Registration fee 500 ETB; six shares at 250 ETB; minimum monthly regular saving 500 ETB; loans after six months of consistent saving; loan products for business, education, health, vehicle and short-term "fast" loans at a higher rate; interest 12–15%. The system must be able to express all of these through master data without code.

## 3. Calendar, time and money

| Topic | Detail |
|---|---|
| Ethiopian calendar | 12 months × 30 days + Pagume (5 days, 6 in a leap year). New year on Meskerem 1 = 11 September (12 September in the year before a Gregorian leap year). About 7–8 years behind the Gregorian year. |
| Months | Meskerem, Tikimt, Hidar, Tahsas, Tir, Yekatit, Megabit, Miyazya, Ginbot, Sene, Hamle, Nehase, Pagume |
| Fiscal year | Government fiscal year runs Hamle 1 – Sene 30 (≈ 8 July – 7 July). Configurable per tenant. |
| Time of day | Ethiopian local time counts hours from sunrise (6:00 AM = 12:00 local). Show standard clock time in the system unless users ask otherwise **(confirm)**. |
| Time zone | East Africa Time, UTC+3, no daylight saving. |
| Currency | Ethiopian Birr (ETB), 100 santim; 2 decimal places. |
| Payroll | Most employers pay monthly; whether a Pagume salary or deduction exists varies **(confirm per employer)**. |
| Holidays | Seed national holidays (Genna, Timket, Adwa, Siklet (Good Friday), Fasika, Labour Day, Patriots' Day, Derg Downfall Day, Enkutatash, Meskel, Eid al-Fitr, Eid al-Adha, Mawlid). Religious holidays move; tenants maintain the list yearly. |

## 4. Language and names

- Amharic (Ge'ez/Ethiopic script) and English in Release 1. Afaan Oromo, Tigrinya and Somali may be needed regionally later; design i18n so new languages are only translation files.
- Names: **given name + father's name + grandfather's name**; there is no family surname. Search and duplicate checks must use all three. Store an Amharic-script version of the full name.
- Font: Noto Sans Ethiopic (or Abyssinica SIL), self-hosted.
- Addresses: Region → Zone / Sub-city → Woreda → Kebele → House number. Many members lack a formal street address.

## 5. Identity and KYC

- **Fayda** national digital ID (12-digit number) is the preferred identifier; Kebele ID, passport and driving licence as alternatives.
- Verification through the national ID program's authorised integration is a Release 2 item; Release 1 stores the number and a document scan.
- Photo and signature (or thumbprint) capture are common in passbook-based SACCOs.

## 6. Payments and channels

| Channel | Notes |
|---|---|
| Cash at branch | Main channel in Release 1; teller module with denominations (Birr notes 5, 10, 50, 100, 200 and coins) |
| Payroll deduction | Very common for employee SACCOs; file exchange with employers |
| Bank transfer / deposit slip | Members deposit at a bank; SACCO reconciles |
| Telebirr (Ethio Telecom) | Mobile money; integration in Release 2 |
| CBE Birr (Commercial Bank of Ethiopia) | Mobile banking wallet; Release 2 |
| M-Pesa Ethiopia (Safaricom Ethiopia) | Mobile money; Release 2 |
| SMS (not in Release 1) | Local aggregators; Amharic SMS uses Unicode, so fewer characters per message — keep templates short |
| Member portal / future app | Most members will use a phone browser on mobile data; keep pages small (data costs matter); login without SMS in Release 1 (branch activation codes) |

## 7. Infrastructure realities

- Connectivity at rural branches can be slow or intermittent: keep pages light, paginate server-side, avoid large downloads, allow retry of failed submissions with idempotency keys.
- Power interruptions: transactions must be atomic; teller UI should show clearly whether a transaction posted.
- Hosting: **decided** — an Ethiopian hosting company, with backups also kept in Ethiopia. When choosing the provider, check: Windows and Linux servers, enough RAM/SSD for PostgreSQL, snapshots and off-server backup storage in-country, wildcard DNS and TLS for portal subdomains, uptime SLA and support hours.

## 8. Sources consulted

- FAOLEX / UNEP LEAP entry for Cooperative Societies Proclamation No. 985/2016
- Addis Fortune reporting on the ECC financial cooperatives directive (2024)
- Capital Ethiopia reporting on the new cooperatives proclamation and SACCO investment (October 2026)
- Ethiopian Ministry of Agriculture site: ECC directives No. 978/2023 (audit) and No. 907/2022 (HR), Cooperatives Organizational Directive
- Addis Ababa University LL.M thesis "Regulation of Savings and Credit Cooperative Societies in Ethiopia" (2021)
- Kefeta Youth SACCO public profile (Amref Ethiopia, 2026)
