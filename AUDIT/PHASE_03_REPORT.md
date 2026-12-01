# PHASE 3 — REPORT: RBAC and Authorization

**Phase:** 3 of 16
**Status:** IN PROGRESS — policy infrastructure implemented, build green.

---

## Phase 3 Objectives

- Create documented permission matrix.
- Audit every controller, action, route, endpoint and resource.
- Admin-only administrative configuration.
- Clerk access limited to permitted reservation and operational actions.
- Registered users manage only their own profiles and bookings.
- Guests can only use explicitly permitted public features.
- Ownership checks on all booking, profile, passenger and payment resources.
- Protect sensitive administrative reports and user records.
- Return 401/403 for API requests instead of MVC redirects.
- Do not trust client-supplied role, user ID or ownership fields.
- Use centralized policies and consistent authorization.
- Prevent IDOR and privilege escalation.

---

## Phase 3 Changes Applied (2026-12-01)

| File | Change |
|---|---|
| `Extensions/ServiceCollectionExtensions.cs` | Centralized named policies: `Admin`, `Clerk`, `AdminClerk`, `RegisteredUser`, `Guest`, `BookingAccess` |
| `Areas/Admin/Controllers/ApiAdminControllers.cs` | Migrated from `[Authorize(Roles=...)]` to `[Authorize(Policy=...)]` |
| `Controllers/ApiBookingControllers.cs` | Migrated from `[Authorize(Roles=...)]` to `[Authorize(Policy=...)]` |

---

## Phase 3 Status

**Phase 3 status:** IN PROGRESS — policy infrastructure + migration applied; build green (0/0); ownership checks and per-role tests pending.

---

## Phase 3 Completion Criteria

- [ ] Consistent enforcement MVC + API.
- [ ] Ownership checks on all resources.
- [ ] 401/403 for API.
- [ ] Per-role positive/negative tests.
