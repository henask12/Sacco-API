# 10 — Glossary

Amharic terms are given as commonly used. The wording used on screens is decided in [17 Amharic Terminology](https://github.com/henask12/Sacco-UI/blob/main/docs/17-amharic-terminology.md), which the owner reviews.

| Term | Meaning |
|---|---|
| SACCO | Savings and Credit Cooperative Society (Amharic: የገንዘብ ቁጠባና ብድር ኅብረት ሥራ ማኅበር) |
| Tenant | One SACCO using the platform, with fully isolated data and configuration |
| ECC | Ethiopian Cooperative Commission, the federal cooperative authority |
| Regional cooperative bureau | Regional government body that registers and supervises cooperatives |
| Bylaws | A SACCO's own rules, approved by its general assembly |
| General assembly (GA) | Meeting of all members; approves bylaws, accounts, dividends |
| Member | Owner-customer of the SACCO |
| Share capital | Members' ownership stake, bought in units at par value; refundable on exit |
| Blocked saving / compulsory saving | Regular, mandatory, locked saving (ግዴታ ቁጠባ); basis for loans and guarantees |
| Voluntary saving | Flexible saving the member can deposit to and withdraw from (የፈቃደኝነት ቁጠባ) |
| Fixed-term deposit | Saving locked for a set term at a set rate |
| Pledge / lock | Part of a savings balance frozen as security for a loan |
| Guarantor | Member who backs another member's loan with their own savings (ዋስ) |
| Guarantee capacity | How much more a member can guarantee: eligible savings × factor − existing exposure |
| Collateral | Asset securing a loan (title deed, vehicle libre, etc.) |
| Libre | Vehicle ownership document in Ethiopia |
| Check-off / payroll deduction | Employer deducts contributions and loan installments from salary and remits to the SACCO |
| DSR | Debt service ratio: installments ÷ net income |
| Flat interest | Interest on the original principal for the whole term |
| Declining (reducing) balance | Interest only on the outstanding principal |
| Annuity / equal installment | Equal payments; interest part falls and principal part rises over time |
| Grace period | Period at the start of a loan with no principal (or no payment) due |
| DPD | Days past due |
| PAR30 | Portfolio at risk: principal of loans more than 30 days overdue ÷ total principal |
| Provisioning | Setting aside expected losses on overdue loans |
| Write-off | Removing an uncollectable loan from the balance sheet (recovery still pursued) |
| Top-up | New loan that pays off an existing one and adds new funds |
| Reschedule / restructure | Changing a loan's repayment terms |
| Maker-checker | One user enters, a different user approves |
| Effective-dated | A version valid from a start date until an end date |
| Business date | The tenant's accounting date, moved forward by end-of-day processing |
| Posting engine | The only component allowed to create journal entries |
| Journal entry | Balanced set of debit and credit lines |
| Subledger | Member-level account or loan records that sum to a GL control account |
| Control account | GL account whose balance equals the sum of a subledger |
| Suspense account | Temporary account for unmatched receipts |
| Idempotency key | Unique key that prevents the same request posting twice |
| RLS | PostgreSQL row-level security |
| BFF | Backend for frontend: the Next.js server layer between browser and API |
| Murabaha | Cost-plus sale used for interest-free financing |
| Qard Hasan | Benevolent, interest-free loan |
| Mudarabah | Profit-sharing arrangement (used for interest-free savings) |
| Iqub (Equb) | Traditional rotating savings group |
| Idir | Traditional community mutual-aid (burial) association |
| Kebele / Woreda / Zone / Region | Ethiopian administrative levels, smallest to largest |
| Fayda | Ethiopia's national digital ID |
| Pagume | 13th month of the Ethiopian calendar (5 or 6 days) |
| Birr (ETB) / santim | Ethiopian currency; 1 Birr = 100 santim |
| Telebirr / CBE Birr / M-Pesa | Mobile money services in Ethiopia |
| RuSACCO | Rural SACCO |
| SACCO union | Federation of primary SACCOs |
| Product engine | The part of the system that builds products from parts, templates and settings |
| Part | A behaviour implemented once in code with a settings schema (e.g. balloon schedule, rotation payout) |
| Slot | A place in a product that takes one part (e.g. Schedule shape, Withdrawal) |
| Template | A preset of parts and default settings used to create products; stored as data |
| Condition | A no-code rule built from field–operator–value clauses |
| Simulator | Runs sample scenarios on a draft product before approval |
| Recurring deposit | Fixed installment saved every period for a set term |
| Balloon | Large final payment of part of the principal |
| Step-up / step-down | Installments that rise or fall at set intervals |
| Seasonal repayment | Payments only in chosen months, e.g. after harvest |
| Tranche | One of several planned partial disbursements |
| Joint liability | Group members are responsible for each other's loans |
| Solidarity group | Small group of members borrowing under joint liability |
| Member portal | Web app where members see their own accounts and history |
| Member API | API surface `/api/v1/me` used by the portal and the future mobile app |
| OIDC / OAuth 2.0 | Standard protocols for login and access tokens |
| PKCE | Proof Key for Code Exchange — secure login flow for browser and mobile apps |
| PWA | Progressive web app — a website that can be installed on a phone home screen |
| Outbox | Table where events are stored with each change, then sent to SMS, push or webhooks |
| shadcn/ui | Component collection whose source code is copied into the project and owned by it |
| TOTP | Time-based one-time password from an authenticator app (second login factor without SMS) |
| Activation code | One-time code issued at the branch so a member can set up portal access |
| IAM | Identity and access management: who can log in, how, and what they may do |
| Authorization server | The IAM component that logs users in and issues tokens (OAuth 2.0 / OpenID Connect) |
| PAR | Pushed Authorization Request: the login request is sent server-to-server first (RFC 9126) |
| DPoP | Proof of possession: tokens only work together with the client's private key (RFC 9449) |
| private_key_jwt | A client proves who it is by signing a short JWT with its private key (RFC 7523) |
| FAPI 2.0 | OpenID Foundation's security profile for financial-grade APIs |
| JWKS | The published set of public keys used to verify tokens |
| Passkey | Phishing-resistant login using the device's built-in authenticator (WebAuthn / FIDO2) |
| Step-up | Asking for fresh MFA before a sensitive action |
| Token exchange | Swapping one token for another with different rights, used for audited support access (RFC 8693) |
| Segregation of duties (SoD) | Rule that one person cannot hold two conflicting permissions |
| Break-glass account | Emergency platform account, kept offline and alarmed |

