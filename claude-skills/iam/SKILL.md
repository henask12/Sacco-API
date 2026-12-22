---
name: iam
description: How to build and change this project's own IAM (Sacco.Iam) — the in-house OAuth 2.0 / OpenID Connect authorization server following RFC 9700 and the FAPI 2.0 Security Profile, plus authentication (passwords, TOTP, passkeys, activation codes), sessions, tokens, DPoP, RBAC, segregation of duties, delegation and security events. Use for anything touching login, tokens, sessions, MFA, roles, permissions or the authorization server endpoints.
---

# Our own IAM

Specification: `docs/15-iam.md` (read the relevant section first). Decision: ADR-021. This is the most security-critical part of the system: be conservative, cite the standard you are implementing, and test against it.

## Golden rules

1. **Own protocol, never own crypto.** Allowed primitives only: `System.Security.Cryptography` (`RandomNumberGenerator`, `Rfc2898DeriveBytes.Pbkdf2`, `HMACSHA1/256/512`, `ECDsa`, `RSA`, `AesGcm`, `CryptographicOperations.FixedTimeEquals`), `Microsoft.IdentityModel.JsonWebTokens` / `Microsoft.IdentityModel.Tokens` (JWS/JWK), ASP.NET Core Data Protection, Fido2NetLib (WebAuthn). Anything else needs an ADR. No OpenIddict, Duende, Keycloak, ASP.NET Core Identity.
2. **Follow the spec text, not memory.** For each behaviour, name the RFC/spec section in a code comment or test name (e.g. `Rfc7636_S256_ChallengeMatchesVector`). If unsure, read the spec before coding.
3. **Fail closed.** Unknown parameter combinations, missing PKCE, unregistered redirect URIs, bad DPoP proofs, expired or reused codes → reject with the standard error (`invalid_request`, `invalid_grant`, `invalid_client`, `invalid_dpop_proof`, …).
4. **No secrets in plain text** anywhere: hash high-entropy tokens (SHA-256), hash passwords (PBKDF2-HMAC-SHA512, versioned), encrypt TOTP secrets and private keys at rest. Never log passwords, codes, tokens or secrets.
5. **Tenant and member come only from the authenticated session/token.** Tenant hint at login (subdomain or SACCO code) is verified against the user record.
6. **Every change keeps the conformance run green** (OpenID Connect Basic/Config OP, FAPI 2.0 Security Profile).

## Required behaviours (checklist)

- PAR required; `/authorize` only accepts a fresh, single-use `request_uri`.
- `response_type=code` only; PKCE S256 required; `state` and `nonce` required; implicit and password grants rejected.
- Redirect URIs exact match against registration; `iss` in the authorization response.
- Confidential clients authenticate with `private_key_jwt`: `aud` must equal the issuer identifier as the only value — reject the token or PAR endpoint URL (RFC 10070); `typ` missing or `client-authentication+jwt`; single-use `jti`; `iat`/`nbf` up to 10 s in the future, reject older than 60 s.
- DPoP: validate proof JWT (`typ: dpop+jwt`, `htm`, `htu`, `iat` window, `jti` replay cache, `ath` on resource calls, nonce if issued); bind codes and tokens to the JWK thumbprint (`cnf.jkt`).
- Access tokens: RFC 9068 JWT, ES256, 10 min, `aud` = one surface, required claims per `docs/15-iam.md §7`.
- Refresh tokens: opaque, hashed. For FAPI (confidential) clients **not rotated** (FAPI 2.0 §5.3.2.1): bound to the client's authentication (usable only with the same client's `private_key_jwt`), not DPoP-bound (RFC 9449 §5), idle timeout tracked on the grant, absolute expiry, revoked with the session. Rotation with reuse detection exists only for a public-client profile (none in Release 1).
- Authorization codes: 60 s, single use; reuse revokes tokens issued from that code.
- Sessions: `sid` in tokens; revoke triggers back-channel logout; idle/absolute timeouts.
- Step-up: sensitive actions require `acr = mfa` and recent `auth_time`; API returns the RFC 9470 challenge.
- Lockout, throttling and no user enumeration on every credential endpoint.
- Permissions never in tokens; resolved server-side with a cache version key that changes on role edits.
- SoD rules checked on every role or permission assignment; IAM changes go through maker-checker.
- Every security-relevant event writes `security_events` (append-only).

## Tests you must add with any IAM change

- **Vectors:** RFC 6238 (TOTP), RFC 7636 Appendix B (PKCE), JWS/JWK examples, WebAuthn samples — as applicable.
- **Attack tests** (RFC 9700 §4): code injection, PKCE downgrade, mix-up, open redirect, CSRF, refresh token replay, DPoP proof replay, token in logs/referrer, clickjacking headers.
- **Negative tests** for every validation rule above (one test per rule).
- **Flow tests** per client type; tenant suspension; lockout; step-up; back-channel logout; token exchange.
- **Isolation tests:** a user of tenant A can never obtain a token for tenant B; a member can never obtain a staff audience.
- Run the conformance suite config in `tests/Sacco.Iam.Conformance` against the test environment before merging protocol changes.

## Adding a new authenticator or grant

1. Check the standard and RFC 9700 for risks; record the decision as an ADR if it widens what the IAM accepts.
2. Update the compliance matrix in `docs/15-iam.md §3` and the data model if needed.
3. Implement behind a feature flag; add `amr` value (RFC 8176) and security events.
4. Add vectors, negative, attack and flow tests; update the conformance config if it affects protocol behaviour.
5. Add translated UI pages/strings (`en`, `am`) and the admin/self-service screens.

## Never

- Accept `alg: none`, symmetric algorithms for access tokens, or keys from the token header (`jwk`, `jku`, `x5u`) except the DPoP proof's own `jwk`.
- Use `Random`, `Guid.NewGuid()` or timestamps as secrets.
- Compare secrets with `==`.
- Put permissions, PII or secrets in tokens or URLs.
- Allow wildcard or partial redirect URI matches.
- Disable a check "for development" without an explicit development-only flag that cannot be enabled in production.
