# PHASE 3 — RBAC AND AUTHORIZATION: PERMISSION MATRIX

**Phase:** 3 of 16
**Audit source:** Phase 0 critical finding SEC-004 — MVC Admin gate (Admin-only) vs API Admin endpoints (`Admin,Clerk`) inconsistency.

---

## 1. Roles

| Role | Value |
|---|---|
| Guest | 0 |
| RegisteredUser | 1 |
| Clerk | 3 |
| Admin | 2 |

---

## 2. Permission Matrix

| Capability | Guest | RegisteredUser | Clerk | Admin |
|---|---|---|---|---|
| Flight search / public results | ✅ | ✅ | ✅ | ✅ |
| Flight details | ✅ | ✅ | ✅ | ✅ |
| Ticket purchase / booking block | ❌ | ✅ | ❌ | ✅ |
| Own booking operations (cancel/reschedule/check-in) | ❌ | ✅ | ✅ | ✅ |
| Profile read / update (own) | ❌ | ✅ | ✅ | ✅ |
| Admin: flight CRUD | ❌ | ❌ | ❌ | ✅ |
| Admin: booking operations / override | ❌ | ❌ | ✅ | ✅ |
| Admin: reports / dashboard | ❌ | ❌ | ✅ | ✅ |
| Admin: cancellation policy CRUD | ❌ | ❌ | ❌ | ✅ |
| Admin: user management | ❌ | ❌ | ❌ | ✅ |
| Payments / refunds | ❌ | ❌ | ❌ | ✅ |

---

## 3. Current Implementation Mapping

| Area | Enforcement | Status |
|---|---|---|
| MVC Admin controllers | `AdminAuthorizeAttribute` (session, Admin) | Present |
| API Admin controllers | `[Authorize(Roles="Admin,Clerk")]` | Present |
| API booking | `[Authorize(Roles="RegisteredUser,Admin,Clerk")]` | Present |
| API profile | `[Authorize]` (any authenticated) | Present |
| Public | anonymous allowed | Present |

---

## 4. Phase 3 Work Items

1. Introduce centralized named authorization policies.
2. Align MVC + API enforcement with the permission matrix.
3. Ensure API returns 401/403 (not redirects).
4. Ownership checks on booking/profile/payment resources (no IDOR).
5. Tests for every role.

**Phase 3 status:** IN PROGRESS — permission matrix created; centralized policies added (`Admin`, `Clerk`, `AdminClerk`, `RegisteredUser`, `Guest`, `BookingAccess`); admin APIs migrated to policies. Build verification pending.
