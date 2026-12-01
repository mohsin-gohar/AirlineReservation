# PHASE 12 — UI/UX and Responsive Frontend Implementation Plan

**Phase:** 12 of 16  
**Status:** PROPOSED (audit complete, implementation not started)  
**Date:** 2026-12-01  
**Constraint:** Read-only audit performed first. No implementation changes applied yet. Do not push/merge/deploy without explicit authorization.

---

## 1. Goals

1. Make the public and Admin/Clerk UI production-ready, responsive, accessible, and workflow-consistent.
2. Fix identified UI defects without regressing Phases 0–11.
3. Preserve carry-forward items as open until verified (BUG-006, round-trip pairing, external test project, real notification delivery).
4. Produce test evidence before claiming completion.

## 2. Non-Goals / Guardrails

- No destructive git operations, no force push.
- No production DB changes; migrations only if required and source-only unless explicitly authorized.
- No marking carry-forward items complete without evidence.
- No silent refactors of unrelated backend behavior.

## 3. Prioritized Workstreams

### Workstream A — Booking Workflow Correctness (Highest Priority)

| Task | Files | Fix | Acceptance Criteria | Evidence |
|---|---|---|---|---|
| A1. Preserve booking draft fields | `Views/Booking/Create.cshtml`, `Views/Booking/TicketOptions.cshtml`, `Controllers/BookingController.cs`, `Models/ViewModels.cs` | Add hidden fields for `IdempotencyKey`, `EmergencyContactName`, `EmergencyContactPhone`; ensure `PassengerDetails` and `Save` round-trip them. | Same booking draft retains idempotency key and emergency contact across steps and retries. | Unit/integration test + manual form-post inspection. |
| A2. Carry search context to booking | `Views/Flight/_FlightCard.cshtml`, `Views/Flight/Results.cshtml`, `Controllers/BookingController.cs` | Pass adults/children/seniors/seatClassId; avoid hardcoded `adults=1`. | Selecting fare from search preserves traveler count and cabin context. | E2E/manual test. |
| A3. Round-trip/multi-leg pairing UI (carry-forward CF-002) | `Flight/Results.cshtml`, booking views/controller/service/models | Implement paired onward/return selection, combined review, itinerary-aware booking draft/persistence. Scope may span Phase 12/13 depending size. | User can book round-trip as a paired itinerary with clear pricing and status. | Integration tests + E2E. Keep open until done. |
| A4. Reschedule fare-difference transparency | `Views/Booking/Reschedule.cshtml`, `BookingController`/service | Show old total, new total, delta/charge/refund before submit. | User sees fare difference before confirming reschedule. | Manual/E2E. |

### Workstream B — Responsive Layout & Admin Usability

| Task | Files | Fix | Acceptance Criteria | Evidence |
|---|---|---|---|---|
| B1. Admin table overflow/mobile behavior | `wwwroot/css/admin.css`, admin table views | Add responsive table container (`overflow-x:auto`), avoid clipping; consider stacked cards for narrow screens for bookings/flights/users. | Admin tables usable at 375px/768px without clipped controls. | Browser screenshots/tests. |
| B2. Admin sidebar accessibility | `Areas/Admin/Views/Shared/_AdminLayout.cshtml`, `wwwroot/js/site.js`, `admin.css` | Add `aria-expanded`, `aria-controls`, Escape close, focus management, optional focus trap. | Keyboard-only users can open/close/navigate sidebar. | Manual keyboard + axe. |
| B3. Flight card/timeline wrapping | `flights.css`, `extras.css`, `tickets.css` | Validate long city names, prices, badges, and action rows at small breakpoints. | No overlap/cutoff at 375/768/1024. | Responsive screenshots. |
| B4. Public nav/mobile polish | `navbar.css`, `_Layout.cshtml`, `site.js` | Verify menu close on navigation/Escape/click outside; add aria state updates. | Mobile nav accessible and stable. | Manual keyboard/mobile emulation. |

### Workstream C — Accessibility & Interaction Quality

| Task | Files | Fix | Acceptance Criteria | Evidence |
|---|---|---|---|---|
| C1. Global a11y baseline | layouts, CSS | Add skip-to-content link, landmark checks, heading order audit, visible focus consistency. | Skip link works; keyboard tab order sensible. | axe/Lighthouse/manual. |
| C2. Confirm/loading/submit behavior | `site.js`, forms | Standardize `data-confirm` for destructive actions; add submit-disable/loading state for POST forms. | No double-submit; destructive actions always confirmed consistently. | Manual slow-network/double-click. |
| C3. Replace inline confirm | `Areas/Admin/Views/CancellationPolicy/Index.cshtml` | Use `data-confirm` modal. | Consistent modal confirmation. | Manual. |
| C4. Error/empty/loading states | views/components | Ensure every list/search/admin table has empty state; add consistent loading indicators where async/delayed. | No blank/broken panels. | Manual tests. |

### Workstream D — Visual Consistency & Content Hygiene

| Task | Files | Fix | Acceptance Criteria | Evidence |
|---|---|---|---|---|
| D1. Remove/retire legacy CSS | `wwwroot/css/site.css`, layout refs | Delete or archive unused legacy stylesheet after reference check. | No references remain; UI unchanged. | grep + smoke. |
| D2. Demo credential gating | `Views/Account/Login.cshtml` | Show demo creds only in Development or remove. | No demo creds in production render. | env-based verification. |
| D3. Hardcoded/incorrect labels | `Views/Booking/Status.cshtml`, `Flight/Details.cshtml` | Bind cabin/status/seat info to actual data. | Boarding pass/details reflect real booking/flight data. | Unit/UI test. |
| D4. External image fallback | home/auth views | Use local assets or CSS fallback for Unsplash images. | No broken hero/auth background on blocked external images. | Network-block test. |

### Workstream E — Verification & Test Coverage (Phase 12→13 bridge)

| Task | Files | Fix | Acceptance Criteria | Evidence |
|---|---|---|---|---|
| E1. Runtime responsive verification | n/a | Test key pages at 375x812, 768x1024, 1280+/1440 widths. | No major layout breakage; screenshots captured. | Screenshots/report. |
| E2. E2E smoke flows | test project | Add Playwright/browser smoke tests for search→book→confirm/cancel/status, login/register, admin CRUD basics. | Critical workflows pass. | Test logs/screenshots. |
| E3. Accessibility scan | n/a | Run axe/Lighthouse on key pages. | No critical/serious a11y violations unresolved or documented. | Reports. |
| E4. Relocate test project (CF-003) | repo/test paths, CI files | Move `AirlineReservation.Tests` under repo or add as tracked solution project; update paths. | CI/dev can run tests from repo. | build/test from repo root. |

## 4. Suggested Execution Order

1. **A1, A2** — booking correctness/state propagation (low UI churn, high value).
2. **B1, B2, C2, C3** — admin usability + interaction safety.
3. **D1-D4** — cleanup/polish.
4. **A3** — round-trip/multi-leg pairing (larger design change; may require dedicated sub-phase).
5. **E1-E4** — evidence, automation, repo hygiene.

## 5. File-Level Change Map (Initial)

- `Views/Booking/Create.cshtml` — add hidden draft fields; submit/loading guard hooks.
- `Views/Booking/TicketOptions.cshtml` — preserve draft/idempotency/emergency contact; loading state.
- `Views/Flight/_FlightCard.cshtml` — parameterize select-fare link.
- `Views/Flight/Results.cshtml` — carry passenger/cabin context; round-trip pairing UI.
- `Views/Booking/Status.cshtml` — bind cabin dynamically.
- `Areas/Admin/Views/Shared/_AdminLayout.cshtml` — sidebar a11y attributes.
- `Areas/Admin/Views/CancellationPolicy/Index.cshtml` — standardize data-confirm.
- `wwwroot/js/site.js` — sidebar keyboard/a11y; form submit guard; keep confirm modal.
- `wwwroot/css/admin.css` — table overflow/mobile patterns.
- `wwwroot/css/site.css` — remove/archive if unused.
- `Views/Account/Login.cshtml` — dev-gate demo credentials.
- `AUDIT/TEST_EVIDENCE.md` — append Phase 12 evidence after implementation.

## 6. Risks & Dependencies

| Risk | Impact | Mitigation |
|---|---|---|
| Round-trip pairing requires domain/model changes | Scope creep | Treat as explicit sub-deliverable; keep CF-002 open until complete. |
| CSS cleanup may regress hidden dependencies | Visual regressions | grep references, smoke test all layouts before deleting `site.css`. |
| Submit guards can block legitimate re-submit after server-side validation errors | UX friction | Re-enable on page load and invalid submission; test anti-forgery/validation flows. |
| No browser automation currently in repo | Evidence gap | Add Playwright in Phase 13 or capture manual screenshots/logs now. |
| Test project outside repo root | CI blind spot | Track relocation as E4; do not claim CI coverage until fixed. |

## 7. Definition of Done for Phase 12 Implementation

Phase 12 can be marked **PASS** only when:

- All High/Medium UI ledger items are fixed or explicitly deferred with approval.
- Booking flow preserves idempotency/context fields and has no known double-submit path.
- Public and admin pages are responsive at mobile/tablet/desktop with evidence.
- Keyboard/a11y baseline passes for nav, forms, dialogs, and admin sidebar.
- Build remains `0 warnings, 0 errors` with `TreatWarningsAsErrors=true`.
- Relevant tests pass; new/updated UI tests added where feasible.
- `AUDIT/PHASE_12_REPORT.md`, `UI_BUG_LEDGER.md`, and `TEST_EVIDENCE.md` updated with real evidence.
- Carry-forward items remain clearly open unless fully resolved with proof.