# UI Bug Ledger — Phase 12 Audit

**Date:** 2026-12-01  
**Status:** Phase 12 implementation in progress; audit findings verified against runtime browser evidence where noted  
**Method:** Static code inspection + runtime in-app browser verification (Chromium) on a Development in-memory database; Lighthouse accessibility/SEO/best-practices; keyboard flows; responsive DOM checks. See `AUDIT/TEST_EVIDENCE_PHASE12.md`.

## Severity Scale
- **Critical:** Broken core workflow/security/data-loss risk with no workaround.
- **High:** Major workflow, security, accessibility, or correctness defect; likely user-facing.
- **Medium:** Significant UX/responsive/consistency issue; workaround may exist.
- **Low:** Polish, maintainability, or minor UX issue.

---

| ID | Severity | Area | File(s) | Symptom / Evidence | User Impact | Proposed Fix | Verification Needed |
|---|---|---|---|---|---|---|---|
| UI-001 | High | Booking form state / idempotency | `Views/Booking/Create.cshtml`, `Views/Booking/TicketOptions.cshtml`, `Controllers/BookingController.cs`, `Models/ViewModels.cs` | Passenger details form posts passenger fields but does not include hidden `Request.IdempotencyKey`. TicketOptions posts hidden request fields (flight/counts) but also omits `IdempotencyKey` and emergency contact fields. `BookingRequest.IdempotencyKey` defaults to `Guid.NewGuid()`; without round-tripping, retry/binding behavior can undermine Phase 7 idempotency intent. | Duplicate purchase/charge risk on retry or fragile booking draft behavior; emergency contact may be lost across steps depending on model binding. | Add hidden fields for `IdempotencyKey`, `EmergencyContactName`, `EmergencyContactPhone` in Create and TicketOptions forms; ensure draft/request round-trips all required fields; add server-side tests for idempotent UI flow. | Unit/integration test for same key retry; manual/E2E double-submit test. |
| UI-002 | High | Round-trip / multi-leg booking workflow | `Views/Flight/Results.cshtml`, `Views/Flight/_FlightCard.cshtml`, `Controllers/BookingController.cs`, `Services/FlightSearchService.cs` | Results render onward and return lists separately. `Select fare` links to `Booking/Create` for a single `flightId`. No paired itinerary selection, no combined pricing/booking persistence, no multi-leg booking UI. | Users cannot complete a true round-trip/multi-leg booking as one itinerary; major functional gap vs. search capability/ARS expectations. | Implement itinerary-aware booking draft (onward + return legs), paired selection UI, combined review/pricing, and persistence/model changes per Phase 5 carryover. | E2E round-trip search→select→book→status; integration tests. |
| UI-003 | High | Admin accessibility / mobile nav | `Areas/Admin/Views/Shared/_AdminLayout.cshtml`, `wwwroot/js/site.js`, `wwwroot/css/admin.css` | Sidebar toggle button has `aria-label` but no `aria-expanded`, no `aria-controls`, no focus trap, no Escape key close. Scrim click closes; keyboard behavior incomplete. | Keyboard/screen-reader users may struggle with admin navigation; mobile a11y defect. | Add `aria-expanded/controls`, focus trap when open, Escape handler, restore focus on close, and ensure nav links are reachable. | Manual keyboard test + axe/Lighthouse audit. |
| UI-004 | High | CSS debt / legacy conflict | `wwwroot/css/site.css`, `Views/Shared/_Layout.cshtml` | `site.css` defines legacy `.topbar`, `.nav-shell`, `.footer-grid` styles but is not referenced by current layouts. Current design uses `base/navbar/...` files. | Dead/conflicting CSS increases regression risk and maintenance confusion; accidental re-include can break layout. | Confirm unused, then remove or archive `site.css`; document design-system source of truth. Add CSS lint/build check if feasible. | Repo search/build + visual smoke test. |
| UI-005 | Medium | Search context propagation | `Views/Flight/_FlightCard.cshtml`, `Views/Flight/Results.cshtml`, `Controllers/BookingController.cs`, `wwwroot/js/site.js` | Flight card `Select fare` hardcodes `adults=1` and passes only `flightId`. Cabin filter is client-side; selected seat class/traveler counts/trip type not carried into booking. | User-selected passengers/cabin can be lost; incorrect booking defaults. | Include `adults/children/seniors/seatClassId/tripType/returnFlightId` in select links or booking draft; preserve via query/session. | E2E search with 2 adults/business → booking reflects same context. |
| UI-006 | Medium | Round-trip UX clarity | `Views/Flight/Results.cshtml` | Return flights section labeled "Select your return" but cards behave same as onward single-leg select; no pairing/selection state. | Confusing UX; users may think they selected round-trip but booked one leg. | Add explicit pairing UI/state, disable ambiguous actions, or clearly mark "Book onward leg only" until pairing implemented. | Manual UX test; E2E. |
| UI-007 | Medium | Double submit / loading states | `wwwroot/js/site.js`, booking/account/admin forms | No global submit guard/spinner/disabled state for non-confirm forms. Confirm modal exists for `data-confirm` only. | Duplicate submissions on slow connections (booking/payment/profile/admin actions). | Add progressive enhancement: on submit disable buttons/show loading text/spinner; re-enable on validation failure/navigation. Exclude GET forms. | Manual slow-network test; E2E double-click test. |
| UI-008 | Medium | Admin table responsiveness | `Areas/Admin/Views/Bookings/Index.cshtml`, `Areas/Admin/Views/Flights/Index.cshtml`, `wwwroot/css/admin.css` | Data tables are wide; admin panel has `overflow:hidden`. Override status form uses inline styles and multiple controls per row. | On mobile/tablet, content may clip or require awkward horizontal scrolling; admin actions hard to use. | Wrap tables in scroll containers (`overflow:auto`) or responsive card layout for mobile; normalize action column width. | Browser responsive test at 375/768/1024px. |
| UI-009 | Medium | Inconsistent destructive confirmation | `Areas/Admin/Views/CancellationPolicy/Index.cshtml` | Delete rule uses `onsubmit="return confirm('...')"` while other destructive actions use Bootstrap `data-confirm` modal. | Inconsistent UX; less stylable/accessible; bypasses shared confirm behavior. | Replace inline confirm with `data-confirm`/`data-confirm-message`. | Manual test. |
| UI-010 | Medium | Production-sensitive demo credential disclosure | `Views/Account/Login.cshtml` | Login page displays `Demo admin: demo@example.com · ChangeMe123!`. | Credential disclosure/bad production hygiene if deployed as-is. | Gate behind Development environment flag/config or remove before production; move demo creds to README/dev docs. | Verify in Production-like environment. |
| UI-011 | Medium | Workflow continuity / deep links | `Views/Home/Destinations.cshtml`, `Views/Home/Offers.cshtml` | "Book now/All fares" and destination actions go to generic `Flight/Search` without prefilled params. | Extra friction; missed conversion/continuity. | Prefill origin/destination/date/seat class query params where known. | Manual click-through tests. |
| UI-012 | Medium | Accessibility baseline gaps | Multiple views, `site.js`, `base.css` | No skip link; sidebar/modal keyboard flow incomplete; icon-only/social/utility controls need consistency audit; contrast not measured; focus visible exists but full tab order unverified. | Accessibility barriers for keyboard and assistive tech users. | Add skip link, audit landmarks/headings/labels, ensure focus trap/Escape for dialogs/offcanvas, run axe/Lighthouse. | axe, keyboard-only, screen reader smoke tests. |
| UI-013 | Low | Cabin/details clarity | `Views/Flight/Details.cshtml`, `Views/Flight/_FlightCard.cshtml` | Details show both seat buckets but CTA always books default adults and no cabin choice. Flight card labels Economy in small text even when cabin filter exists. | User confusion around cabin/seat availability. | Add cabin selector or clearly label fare/cabin; carry selection into booking. | Manual UI review. |
| UI-014 | Low | Hardcoded cabin label | `Views/Booking/Status.cshtml` | Boarding pass grid shows `<b>Economy</b>` regardless of actual booked cabin. | Incorrect ticket display. | Bind cabin from booking/seat class data; fallback only when unknown. | Unit/UI test with business booking. |
| UI-015 | Low | External image dependency | `Views/Home/Index.cshtml`, `Views/Account/Login.cshtml`, `Views/Account/Register.cshtml` | Hero/auth backgrounds use external Unsplash URLs. No local fallback/`onerror` strategy. | Broken/missing imagery on offline/restricted networks. | Use local optimized assets or add graceful fallback backgrounds. | Manual offline/network-block test. |
| UI-016 | Low | Legacy CSS residue | `wwwroot/css/site.css` | Old stylesheet appears obsolete and unreferenced. | Maintenance cost/confusion. | Remove after confirming no references. | `grep` + smoke test. |
| UI-017 | Low | Error-page completeness | `Views/Shared/Error.cshtml`, Program/middleware config (not fully audited here) | Generic error view exists; no dedicated 404/403 UX confirmed. | Poor experience for not-found/forbidden cases. | Add status-code pages with branded actions and support links. | Manual 404/403 tests. |

## Carry-Forward (Not Bugs to Close as Phase 12)

| ID | Status | Item | Notes |
|---|---|---|---|
| CF-001 | Open | BUG-006 historical seed dates | Can cause empty search/featured results; seed strategy refresh needed. |
| CF-002 | Open | Phase 5 multi-leg/round-trip booking pairing/persistence | UI + domain/workflow incomplete. |
| CF-003 | Open | Test project outside repo root | `AirlineReservation.Tests` not tracked in git repo; relocate for CI/ownership. |
| CF-004 | Open | Real notification delivery | Logging delivery only; no SMTP/SMS/push/ops UI. |
| CF-005 | Open | Runtime browser/E2E evidence | No Playwright/mobile/browser compatibility run in this audit. |

## Phase 12 Implementation & Verification Status

Verification environment: ASP.NET Core Development + EF Core **InMemory** provider (Development-only; SQL Server production path unchanged), sandbox payments. Runtime in-app Chromium browser + Lighthouse + keyboard + DOM checks. Build dotnet build --nologo → **0 warnings / 0 errors** (TreatWarningsAsErrors=true); tests **16/16** passing. See AUDIT/TEST_EVIDENCE_PHASE12.md. No real-device testing; viewport-level responsive emulation unavailable in this toolset (see evidence).

| ID | Status | Phase 12 change | Runtime evidence |
|---|---|---|---|
| UI-001 | Fixed | PassengerDetails binds full BookingRequest (param item1 matching tuple output Item1.*); hidden Request.SeatClassId/TripType/IdempotencyKey/EmergencyContact* round-trip; TicketOptions posts hidden context; Save keeps BookingDraft until CreateAsync succeeds; 32-hex idempotency key re-validated server-side. | Reached TicketOptions, key c5e1d547... 32-hex preserved; emergency contact hidden present; booking created AW-374953. |
| UI-002 | **Open (CF-002)** | Not implemented. _FlightCard passes single-leg lightId; return leg tagged IsReturnLeg + TripType context only; no pairing/pricing/persistence. | Return list rendered separately; single-leg booking verified. Keep CF-002 open for dedicated phase. |
| UI-003 | Fixed | _AdminLayout ria-expanded/controls/label, skip link, <main id="adminMain" tabindex="-1">; JS setSidebar adds aria state, body scroll lock, **Escape**, **focus trap**, focus restore, scrim close, close on nav + on desktop. | ria-expanded true/false; dmin-nav-open; Escape closes; focus moves into panel; Lighthouse admin accessibility **1.0**. |
| UI-004 | Fixed | Confirmed zero references; deleted wwwroot/css/site.css. | grep site.css no refs; build green. |
| UI-005 | Fixed | _FlightCard passes dults/children/seniors/seatClassId/tripType; cabin-specific seatsLeft; data-cabin correct; FlightController.Results sets TripType/IsReturnLeg; Create reads cabin + normalizes. | Business hidden SeatClassId=2, Cabin=Business, seats left cabin-correct; economy booking reflects 1 adult. |
| UI-006 | **Open (CF-002)** | Not paired; explicit IsReturnLeg label "· return leg" added; CF-002 remains. | Round-trip renders two lists; single-leg only. |
| UI-007 | Fixed | Global progressive-enhancement submit guard: disable + spinner + ria-busy, restore on pageshow, exclude confirm + [data-skeleton], ignore duplicate submit; confirm uses same guard; search already had skeleton guard. .is-loading/.btn-spinner CSS + reduced-motion. | markSubmitting; double-submit blocked; confirm data-confirm. |
| UI-008 | Fixed | .admin-panel overflow-x:auto + min-width on mobile; kpi single col; scrollable admin tables. | admin scrollW==innerW; media rules present. |
| UI-009 | Fixed | Replaced onsubmit="return confirm(...)" with data-confirm data-confirm-message + shared #confirmModal. | dataConfirmForms 3; no [onsubmit]; #confirmModal. |
| UI-010 | Fixed | Demo credential hint gated HostEnvironment.IsDevelopment(). | renders only in Development; not in Production. |
| UI-011 | Open (not in scope) | Not addressed in this workstream. | — |
| UI-012 | Improved | Admin skip link + <main>; focus trap/Escape; ria; contrast raised .admin-nav .group, .kpi small, .admin-body .hint; meta description; public <main> + skip link. Public home still has pre-existing axe items (see notes). | Admin Lighthouse **1.0/1.0/1.0**; public **0.88/1/1** (pre-existing ria-*/heading/label items). |
| UI-013 | Open (not in scope) | Cabin/seat shown cabin-correct; no Details cabin selector added. | — |
| UI-014 | Fixed | Status.cshtml cabin dynamic Model.SeatClassId==2 ? Business : Economy. | Status shows Cabin Economy; Business dynamic. |
| UI-015 | Improved | Local fallback ackground + linear-gradient, auth ...,linear-gradient(...), .dest-img/.experience-media background color. External Unsplash still used when network available. | fallback CSS present; onerror not needed for backgrounds. |
| UI-016 | Fixed | wwwroot/css/site.css removed. | see UI-004. |
| UI-017 | Fixed | UseStatusCodePagesWithReExecute("/Home/StatusPage","?code={0}"); Home.StatusPage; branded Views/Shared/StatusCode.cshtml 404/403; preserves original status. | 404 → code=404, title "Page not found", scrollW<=innerW. 403 page implemented. |
| CF-001 | **Open (BUG-006)** | Production HasData still has historical fixed seed dates; **not** claiming closure. Development-only InMemory RefreshDemoFlightDatesAsync spreads demo flights to near-future for runtime verification. | verified booking on future seeded flight in Dev; production seed still needs dedicated fix. |
| CF-002 | **Open** | Unchanged; not implemented in UI phase. | — |
| CF-003 | **Open** | Test project remains AirlineReservation.Tests outside repo root; 16/16. | — |
| CF-004 | **Open** | LoggingNotificationDelivery; no real provider. | — |
| CF-005 | **Partially closed** | Real browser evidence captured (screenshots + Lighthouse + keyboard + DOM + console + network). Not a full E2E suite; no real-device testing. | AUDIT/evidence/*.png, AUDIT/TEST_EVIDENCE_PHASE12.md. |


## Phase 12 Premium Aviation Visual Redesign

- **Design system** added wwwroot/css/aviation.css; loaded last public + admin; Premium Editorial Aviation tokens; see AUDIT/AVIATION_DESIGN_SYSTEM.md.
- **UI-004/016** site.css removed stays. **UI-015** local viation-hero.jpg. 
- **UI-003/012** improved; residual color-contrast + heading-order remain (UI-012). Lighthouse home **0.95/1/1**, admin **0.95/1/1**. 
- **UI-010** dev-only demo. **UI-007/C3** preserved. **UI-001/014/A1/A2** preserved. **CF-002 UI-002/006** still open. 
- **UI-011** unchanged. **UI-013** unchanged. 
- See PHASE_12_VISUAL_REDESIGN_REPORT.md, UI_REDESIGN_PAGE_MAP.md, UI_VISUAL_REGRESSION_REPORT.md, ACCESSIBILITY_REPORT.md, SCREENSHOT_EVIDENCE.md, evidence/ui-redesign/.
- Build **0/0**, **16/16**. Not full E2E/real-device. CF-001/002/003/004 open. Not pushed.


## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.

