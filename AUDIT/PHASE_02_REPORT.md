# PHASE 2 — REPORT: Authentication and Account Security

**Phase owner:** OpenCode — Principal Software Architect & Lead QA Engineer
**Phase start:** 2026-12-01
**Phase status:** IN PROGRESS

---

## Phase 2 Objectives

- Registration and login
- Password hashing and verification
- Password reset and change password
- Session lifecycle
- Session expiration
- Secure cookie configuration
- Session fixation protection
- Logout behavior
- JWT issuance and validation
- JWT expiry and signing-key management
- Authentication scheme separation between MVC and API
- Guest access
- Registered-user restrictions
- Remove plaintext password authentication after safe legacy migration strategy
- Remove or disable default demo administrator credentials
- Never seed a production admin account with known credentials
- Never use an insecure fallback JWT signing key
- Require strong environment-provided production secrets
- Validate configuration on startup
- Add account enumeration protection, rate limiting and appropriate lockout protections
- Write automated tests for all authentication cases
- Preserve Aptech requirement: guests can search but cannot block or buy

---

## Phase 2 Changes Applied (2026-12-01)

| File | Change |
|---|---|
| `Extensions/AuthenticationExtensions.cs` | JWT key now required from configuration; required in Production (fail-fast), dev fallback in Development |
| `Program.cs` | Passes `IHostEnvironment` into `AddAirlineAuthentication` |
| `Controllers/AccountController.cs` | Removed plaintext password fallback; hash-only verification |
| `Controllers/ApiControllers.cs` | Removed plaintext password fallback; hash-only verification |

---

## Phase 2 Findings Addressed

| ID | Finding | Severity | Status |
|---|---|---|---|
| SEC-001 | Demo admin user + plaintext password fallback | Critical | **Partial** — fallback removed; demo credential handling pending |
| SEC-002 | Default JWT signing key | Critical | **Fixed** (env-required in Production) |
| SEC-003 | API Admin endpoints return full entities | Critical | Open (Phase 3) |
| SEC-004 | RBAC inconsistency | Critical | Open (Phase 3) |

---

## Phase 2 Completion Criteria

- [ ] No plaintext password authentication remains.
- [ ] Demo admin credentials removed/disabled.
- [ ] JWT signing key from secure env in Production.
- [ ] Session/cookie security hardened.
- [ ] Rate limiting / lockout / enumeration protection.
- [ ] Auth tests written and passing.

**Phase 2 status:** IN PROGRESS — critical security fixes applied; verification pending after rebuild.
