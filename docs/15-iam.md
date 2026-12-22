# 15 — Identity and Access Management (our own IAM)

**Status:** Draft v0.1 (2026-12-22)
**Decision:** [ADR-021](08-decisions.md) — our own IAM, no third-party identity server or framework (replaces ADR-012, OpenIddict)
**Related:** [04 Architecture](04-architecture.md) · [13 API Design](13-api-design.md) · [12 Member Portal](12-member-portal.md) · [05 Data Model §14](05-data-model.md#14-portal-identity-and-iam)

---

## 1. Goal and principles

We build our own IAM as a module of the system (`Sacco.Iam`). It is a full **OAuth 2.0 / OpenID Connect authorization server** plus everything a multi-tenant SACCO platform needs on top: users, tenants, roles, permissions, approvals, sessions and audit.

1. **Ours end to end.** No OpenIddict, Duende IdentityServer, Keycloak, ASP.NET Core Identity, Auth0 or any other identity product. We own the code, the data (in our PostgreSQL, in Ethiopia) and the roadmap.
2. **Standards-compliant, provably.** We implement the IETF and OpenID Foundation standards in §3 and follow the **FAPI 2.0 Security Profile** (the OpenID Foundation's profile for financial-grade APIs, Final since February 2025). Compliance is checked with the OpenID Foundation conformance suite, standard test vectors and an external penetration test (§15).
3. **Our own protocol code, never our own cryptography.** We write the flows, endpoints, stores and policies. Cryptographic primitives come only from vetted libraries: .NET `System.Security.Cryptography`, `Microsoft.IdentityModel.JsonWebTokens` (JWS/JWK handling), ASP.NET Core Data Protection, and Fido2NetLib for WebAuthn attestation parsing. We never invent token formats, ciphers, hashing schemes or random generators.
4. **Secure by default.** The strictest profile applies to our own first-party apps too: PAR, PKCE, private_key_jwt and sender-constrained (DPoP) tokens.
5. **Multi-tenant by design.** Every staff user and member login belongs to exactly one tenant; tenant comes only from the token after login.
6. **Works without SMS** (ADR-018): authenticator apps, passkeys, recovery codes and branch activation codes; SMS OTP can be added later as one more authenticator.

## 2. Scope

| Area | What it covers |
|---|---|
| **Authorization server** | OAuth 2.0 / OIDC endpoints, discovery, JWKS, PAR, token, revocation, introspection, userinfo, logout |
| **Directory** | Platform users, tenants, branches, staff users, member logins, OAuth clients |
| **Authentication** | Passwords and PINs, TOTP, passkeys (WebAuthn), recovery codes, branch activation codes, email reset, step-up |
| **Sessions and devices** | IAM sessions, remembered devices, idle and absolute timeouts, sign out one or everywhere, back-channel logout |
| **Authorization** | Roles, permission catalog, amount limits, branch scope, member scope, segregation of duties, maker-checker for IAM changes |
| **Delegation** | Platform support access to a tenant only with a tenant-granted, time-limited grant (token exchange with an `act` claim) |
| **Key management** | Signing keys, rotation, JWKS publication, emergency rotation |
| **Audit and security events** | Every authentication, authorization change, token anomaly and support access, append-only |
| **Admin and self-service** | Staff app (users, roles, access reviews), platform admin (clients, keys, grants), portal security page (password, MFA, passkeys, sessions) |

## 3. Standards compliance matrix

| Standard | What it gives us | Release | Verified by |
|---|---|---|---|
| RFC 6749 — OAuth 2.0 | Authorization code, refresh token and client credentials grants | R1 | Conformance suite, tests |
| RFC 6750 — Bearer token usage | How APIs receive tokens (superseded by DPoP for our clients) | R1 | Tests |
| **RFC 9700 — OAuth 2.0 Security Best Current Practice** (Jan 2025) | The security rules for the whole design: no implicit or password grants, PKCE, exact redirect matching, refresh token protection, sender-constrained tokens, mix-up and injection defences | R1 | Negative tests per attack, pen test |
| OAuth 2.1 (IETF draft) | Consolidated modern OAuth; we follow its rules | R1 | Review |
| RFC 7636 — PKCE | Code interception protection; **S256 only, always required** | R1 | RFC test vectors, conformance |
| RFC 9126 — Pushed Authorization Requests (PAR) | Authorization requests sent server-to-server, not in the browser URL | R1 | Conformance (FAPI 2.0) |
| RFC 9207 — Issuer identification | `iss` in authorization responses (mix-up defence) | R1 | Conformance |
| RFC 8707 — Resource indicators | Tokens audience-restricted to one API surface (staff, member, platform) | R1 | Tests |
| RFC 9449 — DPoP | Sender-constrained tokens: a stolen token is useless without the client's private key | R1 (BFF), R2 (mobile device keys) | Conformance (FAPI 2.0 with DPoP), tests |
| RFC 7523 — JWT client authentication (`private_key_jwt`) | Confidential clients prove identity with a private key, not a shared secret | R1 | Conformance |
| **RFC 10070** (Nov 2026) — client assertion audience | The assertion's `aud` must be the issuer identifier as its only value (fixes the 2025 audience-injection attack); applies at the token and PAR endpoints | R1 | Tests |
| RFC 9068 — JWT access tokens | Standard access token format (`typ: at+jwt`) | R1 | Tests |
| RFC 7515 / 7517 / 7518 / 7519 — JWS, JWK, JWA, JWT | Signing (ES256, PS256), key publication | R1 | Test vectors |
| RFC 8414 + OpenID Connect Discovery 1.0 | `/.well-known` metadata | R1 | Conformance |
| RFC 7009 — Token revocation | Revoke refresh tokens and sessions | R1 | Conformance, tests |
| RFC 7662 — Token introspection | Internal checks of opaque tokens | R1 | Tests |
| **OpenID Connect Core 1.0** | ID tokens, nonce, userinfo, standard claims, `prompt`, `max_age`, `acr_values`, `auth_time`, `amr` | R1 | Conformance (Basic OP, Config OP) |
| OpenID Connect RP-Initiated Logout 1.0 | Logout from the apps | R1 | Conformance |
| OpenID Connect Back-Channel Logout 1.0 | "Sign out everywhere" reaches both apps | R1 | Tests |
| RFC 9470 — Step-up authentication challenge | Sensitive actions demand fresh MFA | R1 | Tests |
| RFC 8176 — AMR values | Standard names for how the user authenticated | R1 | Tests |
| RFC 8693 — Token exchange | Audited platform support access acting inside a tenant | R1 | Tests |
| RFC 6238 — TOTP | Authenticator-app codes | R1 | RFC 6238 test vectors |
| W3C WebAuthn / FIDO2 passkeys | Phishing-resistant login without SMS | R1 (staff), R1 optional (members) | WebAuthn test vectors, browser tests |
| **FAPI 2.0 Security Profile** (Final) | Financial-grade profile combining the above | R1 target | OpenID Foundation FAPI 2.0 conformance tests |
| RFC 8252 — OAuth for native apps | Flutter app login through the system browser | R2 | Conformance, tests |
| RFC 9396 — Rich Authorization Requests | Fine-grained consent (e.g. a specific payment) | R2 (with payments) | Tests |
| FAPI 2.0 Message Signing | Signed requests/responses | Later, if required | Conformance |
| RFC 7591/7592 — Dynamic client registration | Not needed: closed system, clients registered by platform admin | Not planned | — |
| Implicit grant, password (ROPC) grant | Forbidden by RFC 9700 | Never | Tests assert rejection |
| NIST SP 800-63B | Password, authenticator and session guidance | R1 | Checklist |
| OWASP ASVS 5.0 | Security verification: Level 2 overall, Level 3 for authentication, session and OAuth chapters | R1 | Checklist, pen test |
| Ethiopian Personal Data Protection Proclamation | Consent, retention, breach notice | R1 | Legal review (Q17) |

## 4. Actors and identities

| Actor | Lives in | Logs in to | Token audience |
|---|---|---|---|
| Platform user | Platform (no tenant) | Platform admin area | `platform_api` |
| Staff user | One tenant (+ branch) | Staff app | `staff_api` |
| Member login | One tenant (linked to one member) | Member portal (later mobile) | `member_api` |
| OAuth client | Platform registry | — (machine) | As registered |

- **Tenant at login:** portal from the SACCO subdomain (decided); staff app from a SACCO code entered once and remembered on the device. The IAM verifies the user belongs to that tenant.
- **One issuer** for the platform (e.g. `https://id.<domain>`), one key set; every token carries `tenant_id`.
- `sub` is a stable opaque UUID, never a member number or phone.
- A staff member who is also a member has two separate identities.
- Tenant suspended → all its sessions and refresh tokens revoked, logins blocked.

## 5. Authentication

### 5.1 Passwords and PINs
- Staff: minimum 12 characters; members: minimum 8 (or a 6-digit PIN if the tenant enables PINs — weaker, so only with lockout and optional MFA). Maximum at least 64; all printable characters and spaces allowed; no composition rules; no forced periodic change (NIST SP 800-63B).
- Blocked: common and breached passwords from an offline list shipped with the system (no calls to outside services), and passwords containing the user's name, member number or SACCO name.
- Storage: PBKDF2-HMAC-SHA512 with OWASP-recommended iterations (≥ 210,000), 16-byte random salt, versioned hash format; re-hashed at login when parameters are raised.
- No user enumeration: identical responses and timing for unknown users and wrong passwords.

### 5.2 Throttling and lockout
- Per account: progressive delay after failures, temporary lockout after a configurable number (default 5), unlock by time, by staff (audited) or by reset.
- Per IP and per tenant: rate limits on login, MFA, activation and reset endpoints.

### 5.3 Second factors (MFA)
| Factor | Details |
|---|---|
| TOTP (RFC 6238) | 6 digits, 30 s, ±1 step; secret encrypted at rest; used steps recorded to block replay; QR enrollment with confirmation code |
| Passkeys (WebAuthn) | Platform or roaming authenticators; user verification required; multiple passkeys per user; counter/clone checks |
| Recovery codes | 10 single-use codes, shown once, stored hashed |
| SMS OTP | Later (ADR-018) |

**MFA policy:** mandatory for platform users and for staff with any money-moving, approval or IAM permission; optional for other staff and for members (tenant setting, default optional).

### 5.4 Activation and recovery (no SMS)
- **Member activation code:** issued by staff at the branch (audited), 12 characters from an unambiguous alphabet, single use, expires (default 72 h), stored hashed; also used for branch-assisted resets.
- **Staff onboarding:** invitation link (single use, 24 h) or activation code, then password + MFA enrollment before first access.
- **Email reset:** signed single-use link, 30 minutes, only if a verified email is on file.
- Any reset revokes all sessions and refresh tokens of that user.

### 5.5 Step-up authentication (RFC 9470)
Actions such as approving loans above a threshold, reversing transactions, changing roles, issuing activation codes, rotating keys or enabling support access require `acr = mfa` and `auth_time` within a configurable window (default 10 minutes). The API answers with a step-up challenge; the app sends the user back through the IAM.

### 5.6 Risk signals
New device or browser, many failures, or unusual login hours → require MFA if enrolled, record a security event, show it on the user's security page and the tenant's security report.

## 6. Authorization server

### 6.1 Endpoints

| Endpoint | Purpose |
|---|---|
| `GET /.well-known/openid-configuration`, `/.well-known/oauth-authorization-server` | Metadata |
| `GET /oauth/jwks` | Public signing keys |
| `POST /oauth/par` | Pushed authorization request (required) |
| `GET /oauth/authorize` | Starts login with a `request_uri` from PAR |
| `POST /oauth/token` | `authorization_code`, `refresh_token`, `client_credentials`, `urn:ietf:params:oauth:grant-type:token-exchange` |
| `POST /oauth/revoke` | Revocation |
| `POST /oauth/introspect` | Introspection (internal clients only) |
| `GET/POST /oauth/userinfo` | Claims about the user |
| `GET /oauth/logout` | RP-initiated logout; triggers back-channel logout to clients |
| `/login`, `/mfa`, `/activate`, `/reset`, `/select-tenant`, `/security` | IAM pages (server-rendered, English/Amharic, tenant branding) |

No consent screen for first-party clients; consent screens arrive only if third-party clients are ever allowed.

### 6.2 Flows

| Client | Flow |
|---|---|
| Staff app, portal (Next.js BFF) | PAR → authorization code + PKCE (S256) → token request with `private_key_jwt` and a DPoP proof → DPoP-bound access token + a non-rotating refresh token bound to the client's authentication, kept server-side (httpOnly cookie holds only a session reference) |
| Member mobile app (R2, Flutter) | RFC 8252 system browser + PAR + PKCE + DPoP with a device key. FAPI 2.0 expects confidential clients, so the design (per-install client keys or a mobile BFF) is decided when the app is built |
| Integrations (later) | Client credentials + `private_key_jwt` + DPoP |
| Platform support | Token exchange: support user's token + active tenant grant → short-lived tenant token with `act` claim; every call audited |

### 6.3 Request validation rules (from RFC 9700 / FAPI 2.0)
- Redirect URIs pre-registered and matched exactly; no wildcards; HTTPS only (except registered localhost in development).
- `state` and `nonce` required; PKCE S256 required; `response_type=code` only.
- Authorization codes single use, 60 s, bound to client, redirect URI, PKCE challenge and DPoP key; reuse revokes tokens issued from that code.
- `iss` returned in the authorization response.
- Requested `resource` must be one the client is allowed; token `aud` set to it.
- `private_key_jwt` assertions: `aud` must equal the issuer identifier exactly, as a single value; the token or PAR endpoint URL is rejected (RFC 10070). `typ` may be missing or `client-authentication+jwt`. `jti` is single-use; `iat`/`nbf` may be up to 10 s in the future; assertions older than 60 s are rejected.

## 7. Tokens

| Token | Format | Default lifetime | Notes |
|---|---|---|---|
| PAR `request_uri` | Opaque | 60 s | Single use |
| Authorization code | Opaque, 256-bit random | 60 s | Single use; stored hashed |
| Access token | JWT (RFC 9068), ES256 (PS256 also supported) | 10 min | `cnf.jkt` (DPoP), `aud`, `iss`, `sub`, `client_id`, `tenant_id`, `actor_type`, `member_id` or `branch_id`, `scope`, `acr`, `amr`, `auth_time`, `sid`, `jti` |
| Refresh token | Opaque, 256-bit random | Staff: 30 min idle / 10 h absolute. Members: 15 min idle / 12 h absolute (web). Configurable per tenant | Stored hashed. **For FAPI clients (our BFFs and the future mobile app, all confidential): not rotated** (FAPI 2.0 §5.3.2.1); bound to the client's authentication, so only the same client with its `private_key_jwt` can use it; not DPoP-bound (RFC 9449 §5); idle timeout tracked on the grant; absolute expiry kept; revoked with the session. Rotation with reuse detection is only for a non-FAPI public-client profile, which Release 1 does not have |
| ID token | JWT | 5 min | For the client only, never sent to APIs |

- **Permissions are not in the token.** Scopes are coarse (`openid`, `profile`, `offline_access`, `staff_api`, `member_api`, `platform_api`); fine-grained permissions are resolved per request from the database (cached with a version key), so role changes apply immediately.
- **Signing keys:** ES256 (P-256) primary; private keys encrypted at rest (Data Protection keyring with a protected key file on Linux / DPAPI on Windows; HSM later); rotated every 90 days with overlap in the JWKS; documented emergency rotation.
- **Emergency revocation:** a small denylist by `sid`/`jti` checked by the API middleware (cached), used when a session must die before its access token expires.

## 8. Sessions and devices

- Each login creates an IAM session (`sid`) tied to a device record; listed in the user's security page and to tenant admins.
- Revoke one session or all sessions; revocation triggers back-channel logout to the staff app and portal.
- Idle and absolute timeouts per actor type (configurable per tenant); optional limit on concurrent staff sessions.
- IAM session cookie: `__Host-` prefix, Secure, HttpOnly, SameSite=Lax, rotated after login and after step-up.

## 9. Authorization (access control)

- **RBAC:** permission catalog (`loans.approve`, `iam.users.manage`, …) defined in code; roles defined per tenant as data; role → permissions + amount limits.
- **Resource checks:** branch scope for branch staff; member scope for members; amount limits from the role; tenant from the token.
- **Segregation of duties:** configurable conflicting permission pairs (e.g. `journal.post` + `journal.approve`, `iam.users.create` + `iam.users.approve`) cannot be granted to the same user; violations blocked on assignment and reported.
- **Maker-checker for IAM:** creating staff users, changing roles or permissions, resetting MFA, unlocking platform users and granting support access need a second approver.
- **Access reviews:** report of who has which role and permission per tenant, for auditors; staff accounts unused for N days (default 60) are disabled automatically.
- **Break-glass platform account:** credentials stored offline, MFA required, every use alerts and is audited.

## 10. Security controls

- Strict CSP, `frame-ancestors 'none'`, CSRF tokens on all IAM forms, HSTS.
- Constant-time comparison for secrets (`CryptographicOperations.FixedTimeEquals`); random values only from `RandomNumberGenerator`.
- High-entropy tokens stored as SHA-256 hashes; passwords as PBKDF2; TOTP secrets and private keys encrypted.
- Never log passwords, codes, tokens or secrets; log token IDs (hashed) only.
- Clock skew tolerance 60 s; servers synchronised with NTP.
- Allowed libraries for IAM (anything else needs an ADR): `System.Security.Cryptography`, `Microsoft.IdentityModel.JsonWebTokens` / `Microsoft.IdentityModel.Tokens`, ASP.NET Core Data Protection, Fido2NetLib.

## 11. Audit and security events

Recorded (append-only, with tenant, actor, IP, device, client, result): login success/failure, MFA enroll/remove/use, password change/reset, activation code issued/used, lockout/unlock, refresh token misuse (wrong client, revoked or expired), session revoked, step-up, role/permission changes, SoD violations blocked, client and key changes, support access start/end, break-glass use. Tenant admins see their tenant's events; members see their own on the portal security page.

## 12. Admin and self-service screens

| Where | Screens |
|---|---|
| Staff app (tenant admin) | Users, roles and permissions (with SoD warnings), MFA status and reset (maker-checker), unlock, member activation codes, sessions, access review report, security events, tenant IAM settings (timeouts, MFA policy, PIN allowed) |
| Platform admin | OAuth clients, redirect URIs and client keys, signing key rotation, support access grants, break-glass, platform users |
| Member portal | Change password/PIN, set up TOTP, passkeys, recovery codes, sessions and devices, security events |

## 13. Data (summary)

See [05 Data Model §14](05-data-model.md#14-portal-identity-and-iam): `staff_users`, `member_logins`, `platform_users`, `iam_credentials`, `iam_activation_codes`, `iam_sessions`, `iam_devices`, `oauth_clients`, `oauth_client_keys`, `oauth_par_requests`, `oauth_authorization_codes`, `oauth_refresh_tokens`, `oauth_signing_keys`, `oauth_denylist`, `sod_rules`, `support_access_grants`, `security_events`.

## 14. Module structure

```
src/Sacco.Iam/
├─ AuthorizationServer/   discovery, jwks, par, authorize, token, revoke, introspect, userinfo, logout
├─ Authentication/        passwords, totp, passkeys, recovery codes, activation codes, step-up, risk
├─ Sessions/              sessions, devices, back-channel logout
├─ Directory/             staff users, member logins, platform users, clients
├─ AccessControl/         permission catalog, roles, limits, SoD, maker-checker hooks, access reviews
├─ Keys/                  signing keys, rotation, encryption at rest
├─ Delegation/            token exchange, support grants
├─ Pages/                 Razor Pages for login, MFA, activation, reset, security (en/am, tenant branding)
└─ Audit/                 security events
src/Sacco.Iam.Validation/ shared token + DPoP validation used by the API (resource server)
tests/Sacco.Iam.Tests/    RFC vectors, attack tests, flow tests
tests/Sacco.Iam.Conformance/  scripts and config to run the OpenID conformance suite against UAT
```

Hosted in the API process in Release 1 (separate host name `id.<domain>`), can move to its own process later without code changes.

## 15. Testing and compliance verification

1. **Test vectors:** RFC 6238 (TOTP), RFC 7636 (PKCE), JWS/JWK examples, WebAuthn sample attestations.
2. **Attack tests** for every RFC 9700 threat: code injection, PKCE downgrade, mix-up, open redirect, CSRF, refresh token replay, token leakage via referrer and logs, clickjacking.
3. **Flow tests** for every client type, including tenant suspension, lockout, step-up, back-channel logout, token exchange.
4. **Fuzzing** of request parsers (authorize/PAR parameters, JWTs, DPoP proofs).
5. **OpenID Foundation conformance suite**: OpenID Connect Config OP and Basic OP profiles, and FAPI 2.0 Security Profile OP tests (with DPoP and private_key_jwt), run against UAT before each release. Formal self-certification is optional (it has a fee for non-members).
6. **OWASP ASVS 5.0** checklist: Level 2 overall, Level 3 for authentication, session management and OAuth/OIDC requirements.
7. **External penetration test** of the IAM and APIs before go-live (Phase 10).
8. **Threat model** written in Phase 1A and reviewed every phase.

## 16. Phasing

| Release | IAM deliverables |
|---|---|
| R1 — Phase 1A | Everything in §3 marked R1: authorization server with PAR, PKCE, private_key_jwt, DPoP (BFF), OIDC, discovery, JWKS, revocation, introspection, logout (RP-initiated and back-channel), passwords, TOTP, passkeys (staff), recovery codes, activation codes, step-up, sessions, RBAC, SoD, maker-checker hooks, token exchange, audit, admin screens, conformance suite runs |
| R1 — Phase 9 | Member logins, portal security page, member passkeys (optional) |
| R1 — Phase 10 | ASVS review, conformance run, external pen test |
| R2 | Native app support (RFC 8252, device-bound DPoP), SMS OTP, Rich Authorization Requests for payments, message signing if needed |
