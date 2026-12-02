# PHASE 0 — SECURITY FINDINGS

**Audit owner:** OpenCode — Principal Software Architect & Lead QA Engineer
**Mode:** READ-ONLY

---

## Critical Findings

| ID | Finding | Severity | Area | Status |
|---|---|---|---|---|
| SEC-001 | Demo admin user seeded with known credentials (`demo@example.com` / `ChangeMe123!`) | Critical | Auth | Open |
| SEC-002 | Default / fallback JWT signing key in use | Critical | Auth | Open |
| SEC-003 | Admin API endpoints return full entity records | Critical | API | Open |
| SEC-004 | Admin API authorizes `Clerk`; MVC Admin gate allows only `Admin` — inconsistent RBAC | Critical | RBAC | Open |
| SEC-005 | Build failure: duplicate EF Core migration designer partial class causes compile error | Critical | Build/Data | **OPEN — CONFIRMED** |

---

## Detail — SEC-005 (Build Failure)

**Evidence:**
```
Migrations/20260910120000_CheckInAndNewsletter.Designer.cs(14,6): error CS0579: Duplicate 'DbContext' attribute
Migrations/20260910200340_CheckInAndNewsletter.Designer.cs(14,6): error CS0579: Duplicate 'Migration' attribute
Migrations/20260910200340_CheckInAndNewsletter.Designer.cs(19,33): error CS0111: Type 'CheckInAndNewsletter' already defines a member called 'BuildTargetModel'
```

**Root cause:** Two designer files declare `partial class CheckInAndNewsletter`:
- `Migrations/20260910120000_CheckInAndNewsletter.Designer.cs`
- `Migrations/20260910200340_CheckInAndNewsletter.Designer.cs`

Both are partial declarations of the same class → duplicate attributes/members.

**Remediation:** Remove the orphaned/stale designer (`20260910120000_CheckInAndNewsletter.Designer.cs`) or rename the migration class. Reference fix exists on branch `origin/cline/mnpbh3fc` commit `9498657` ("Fix build-blocking duplicate migration").

**Verification:** `dotnet build` must pass with 0 errors.

**Resolution applied during Phase 1 transition:** Orphaned designer `Migrations/20260910120000_CheckInAndNewsletter.Designer.cs` removed; rebuild re-run. Result pending.

---

## High Findings

| ID | Finding | Severity | Area | Status |
|---|---|---|---|---|
| SEC-101 | API booking logic does not enforce seat class selection | High | Inventory | Open |
| SEC-102 | Seat updates / booking ops lack concurrency protection | High | Inventory | Open |
| SEC-103 | Reschedule flow assumes economy seats | High | Booking | Open |
| SEC-104 | Notification worker does not send actual messages | High | Notifications | Open |
| SEC-105 | Booking/payment/refund ops need atomic transaction boundaries | High | Financial | Open |
| SEC-106 | Seeded flights with historical dates | High | Data | Open |

---

## Medium Findings

| ID | Finding | Severity | Area | Status |
|---|---|---|---|---|
| SEC-201 | README practically empty | Medium | Docs | Open |
| SEC-202 | Warnings not treated as errors | Medium | Quality | Open |

---

## Security Acceptance Criteria (Phase 0)

- [ ] Build passes.
- [ ] No plaintext passwords / default credentials in production paths.
- [ ] JWT signing key from secure config only.
- [ ] API admin endpoints never return full entities.
- [ ] RBAC consistent between MVC and API.


## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.

