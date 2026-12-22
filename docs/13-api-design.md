# 13 — API Design (web now, mobile-ready)

**Status:** Draft v0.1 (2026-11-29)
**Related:** [04 Architecture](04-architecture.md) · [12 Member Portal](12-member-portal.md) · [15 IAM](15-iam.md) · [08 Decisions ADR-014, ADR-021](08-decisions.md)

There is no mobile app in Release 1. The API is designed so that a mobile app (members first, field staff later) can be added **without changing or duplicating backend logic**. The rules below apply to every endpoint from day one.

---

## 1. Principles

1. **API-first.** All business logic, validation, authorization and calculations live in the .NET API. The web apps are clients like any other. If a screen needs data, there is an API endpoint for it.
2. **One API, separate surfaces.** One deployment, with route groups, scopes and OpenAPI documents per audience.
3. **Standard auth** that works for browsers and native apps (OAuth 2.0 / OpenID Connect).
4. **Stable contracts.** Versioned, backward compatible within a version, checked automatically in CI.
5. **Built for bad networks.** Small payloads, compression, caching, safe retries.

## 2. API surfaces

| Surface | Base path | Clients | Token scope |
|---|---|---|---|
| Staff API | `/api/v1/...` | Staff web app; later a field-officer app | `staff_api` |
| Member API | `/api/v1/me/...` | Member portal; later the member mobile app | `member_api` |
| Platform API | `/api/v1/platform/...` | Platform admin UI | `platform_api` |
| Integration API (later) | `/api/v1/integrations/...` | Employers, payment providers (callbacks), banks | `integration_api` (client credentials) |
| Catalog / public | `/api/v1/public/...` | Login screens (tenant branding, languages) | none |

- Each surface has its own OpenAPI document: `/openapi/staff-v1.json`, `/openapi/member-v1.json`, `/openapi/platform-v1.json`.
- A token for one surface is rejected on another (scope + audience checks).
- The Member API never accepts a member ID or tenant ID from the client: both come from the token.

## 3. Authentication and sessions

**Decided (ADR-021):** our own IAM — a standards-compliant OAuth 2.0 / OpenID Connect authorization server following RFC 9700 and the FAPI 2.0 Security Profile. Full detail in [15 IAM](15-iam.md).

| Client | Type | Flow | Token storage |
|---|---|---|---|
| Staff web (Next.js) | Confidential (server) | PAR + Authorization Code + PKCE, `private_key_jwt`, DPoP-bound tokens; Next.js server holds tokens (BFF) | Server-side; httpOnly, Secure, SameSite cookie holds only a session reference |
| Member portal (Next.js) | Confidential (server) | Same as staff web | Same |
| Member mobile app (later, Flutter) | Decided in R2 (per-install keys or mobile BFF, to meet FAPI 2.0) | PAR + Authorization Code + PKCE through the system browser (RFC 8252), DPoP with a device key | Secure storage (Keychain / Android Keystore); biometric unlock on the device |
| Integrations (later) | Confidential | Client credentials + `private_key_jwt` + DPoP | Server-side key store |

- **Login pages** are served by our IAM (Razor Pages, English/Amharic, tenant logo), so every client shares one login, MFA and lockout implementation.
- **Member login:** tenant from the portal subdomain + member number or phone + password/PIN; first-time activation with a one-time code issued at the branch; optional authenticator-app (TOTP) second factor. No SMS in Release 1 (ADR-018); SMS OTP can be added later as another factor without API changes.
- **Staff login:** username + password, optional TOTP (SMS OTP later); branch and role claims.
- **Tokens:** DPoP-bound JWT access tokens, 10 minutes; APIs reject a token without a valid DPoP proof; refresh tokens bound to the client's authentication and not rotated (FAPI 2.0), with idle and absolute expiry; sessions listed and revocable (`GET/DELETE /api/v1/me/sessions`).
- **Claims:** `sub`, `tenant_id`, `actor_type` (`staff` | `member` | `platform`), `member_id` (members), `branch_id` (staff), scopes. Permissions are resolved server-side, not put in the token.
- **Device binding (mobile, later):** `POST /api/v1/me/devices` registers a device with its public key and push token; sensitive actions can require a signed device challenge.

## 4. Versioning and compatibility

- URL major version: `/api/v1`. Within v1, only **additive** changes: new endpoints, new optional fields, new enum values (clients must ignore unknown fields and handle unknown enum values gracefully).
- Breaking changes go to `/api/v2`; v1 stays supported for at least 12 months after v2 ships. Deprecated endpoints return `Deprecation` and `Sunset` headers.
- CI runs an OpenAPI breaking-change check (e.g. oasdiff) against the last released contract and fails on breaking changes in v1.
- **Client version check:** clients send `X-Client-Name` and `X-Client-Version`. The API can respond `426 Upgrade Required` with a message when a mobile app is below the minimum supported version (configured per client).

## 5. Resource and payload conventions

| Topic | Rule |
|---|---|
| Naming | Plural nouns, kebab-case paths, camelCase JSON. Actions as sub-resources: `POST /loan-applications/{id}/submit` |
| IDs | UUID strings |
| Money | Strings with 2 decimals + currency: `{"amount": "1250.00", "currency": "ETB"}` (or `amount` string where currency is implied by context) |
| Rates | Fraction strings: `"0.130000"` |
| Dates | ISO `YYYY-MM-DD` (Gregorian). **Member API** also returns a display field in the Ethiopian calendar for key dates, e.g. `"valueDate": "2026-11-29", "valueDateEt": "2019-03-20"`, so mobile clients don't need a converter |
| Timestamps | ISO 8601 UTC with `Z` |
| Enums | String codes (`"ACTIVE"`), never integers |
| Localized text | `Accept-Language: am` or `en`; reference names and error messages returned in that language; bilingual fields where both are needed (`nameEn`, `nameAm`) |
| Nulls | Omit or `null` consistently per field; document which |
| Aggregates for screens | Provide **summary endpoints** for heavy screens to avoid many round trips on mobile, e.g. `GET /api/v1/me/dashboard` returns balances, next due, alerts in one call |

## 6. Lists, paging and filtering

- **Feeds** (transactions, notifications, audit): cursor pagination — `?limit=50&cursor=...`, response has `items` and `nextCursor`. Stable with new inserts and cheap for infinite scroll on mobile.
- **Admin tables** (staff): page/pageSize (max 200) with `totalCount`.
- Filters as query parameters (`from`, `to`, `type`, `status`); sort with `sort=field` / `sort=-field`; only documented fields.

## 7. Errors

RFC 9457 ProblemDetails, always with a stable machine code:

```json
{
  "type": "https://docs.sacco.example/errors/SAV_INSUFFICIENT_AVAILABLE_BALANCE",
  "title": "Insufficient available balance",
  "status": 422,
  "code": "SAV_INSUFFICIENT_AVAILABLE_BALANCE",
  "detail": "Available balance is 1,200.00 ETB.",
  "errors": { "amount": ["Must be at most 1200.00"] },
  "traceId": "00-…"
}
```

- `title`/`detail` localized by `Accept-Language`; clients branch on `code`, never on text.
- Status codes: 400 validation, 401 unauthenticated, 403 forbidden, 404 not found (also for other tenants' or members' resources), 409 conflict/concurrency, 412 precondition failed (ETag), 422 business rule, 426 upgrade required, 429 rate limited.

## 8. Reliability on poor networks

- **Idempotency:** every POST that creates or moves something requires `Idempotency-Key`; the API stores the key and returns the original response on retry.
- **Optimistic concurrency:** resources return `ETag`; updates require `If-Match`, otherwise 428/412.
- **Caching:** GETs return `ETag` and `Cache-Control: private`; clients send `If-None-Match` and get `304 Not Modified` without a body.
- **Compression:** Brotli/gzip enabled for JSON.
- **Timeouts and retries:** clients retry idempotent requests with backoff; servers keep requests under 10 seconds (long work becomes a background job with a status endpoint).
- **Long operations** (statements, reports, bulk imports): `POST` returns `202 Accepted` + `Location` of a job resource; the client polls or gets a notification; result is a file download.

## 9. Files

- Statements, receipts, schedules and reports are generated by the API (QuestPDF/ClosedXML), never by the web app, so mobile gets the same documents.
- Downloads: `GET` with the access token, or a short-lived signed URL (`/files/{id}?sig=…&exp=…`) for opening in a browser or mobile viewer.
- Uploads (later from mobile, e.g. documents): multipart with size and type limits, virus scan hook, stored per tenant.

## 10. Notifications and events

- Domain events are written to an **outbox** table in the same transaction as the change, then dispatched to the member inbox now, and to SMS and push notifications later — no change to business code when those channels are added.
- Member inbox: `GET /api/v1/me/notifications` (cursor), `POST /api/v1/me/notifications/{id}/read`. The portal uses it now; mobile uses the same endpoints plus push.
- Integration webhooks (later) use the same outbox.

## 11. Security

- TLS 1.2+ only, HSTS on web hosts.
- Rate limiting per user, client and IP (stricter on login, OTP and statement endpoints).
- No secrets in any client app; mobile uses PKCE (no client secret).
- CORS: none needed for the Next.js BFF pattern; allow only known origins if a browser ever calls the API directly.
- Member isolation tests: for every Member API endpoint, member A cannot read or change member B's data (same tenant) — in addition to the tenant isolation suite.
- Audit: member sign-ins, statement downloads, session revocations.
- Mobile hardening (later): certificate pinning option, jailbreak/root detection, screenshot blocking on sensitive screens.

## 12. Clients and code generation

- TypeScript clients for the web apps are generated from the OpenAPI documents in CI (`packages/api-client`).
- Mobile (later, on customer request — ADR-019): a **Flutter** app with a Dart client generated by openapi-generator from `member-v1.json`. Ethiopian display dates in Member API responses mean the app needs no calendar converter.
- Each endpoint has examples in OpenAPI; a Postman/Bruno collection is generated for testers.

## 13. Mobile-readiness checklist (for every new endpoint)

- [ ] Lives in the right surface; scope and audience enforced
- [ ] No tenant or member ID taken from the client (Member API)
- [ ] All data the UI needs is in the response (no server-side logic in Next.js)
- [ ] Money/rates as strings, dates ISO (+ Ethiopian display on Member API)
- [ ] Cursor pagination for feeds
- [ ] Idempotency-Key on creating/moving POSTs; ETag on updatable resources
- [ ] Localized ProblemDetails with stable codes
- [ ] Documented in OpenAPI with examples; no breaking change in v1
- [ ] Tenant and member isolation tests added
