# PHASE 0 — BUG LEDGER

**Audit owner:** OpenCode — Principal Software Architect & Lead QA Engineer
**Mode:** READ-ONLY

---

## Open Bugs / Blockers

| ID | Title | Severity | File / Area | Phase | Status |
|---|---|---|---|---|---|
| BUG-001 | Build failure: duplicate EF Core migration designer partial class (`CheckInAndNewsletter`) | Critical | `Migrations/` | 1 | **OPEN — CONFIRMED** |
| BUG-002 | Demo admin credentials / plaintext password fallback | Critical | Auth | 2 | Open |
| BUG-003 | Default JWT signing key | Critical | Auth | 2 | Open |
| BUG-004 | API admin endpoints return full entities | Critical | API | 3 | Open |
| BUG-005 | Notification worker does not send actual messages | High | Notifications | 11 | Open |
| BUG-006 | Seeded flights have historical dates → empty search results | High | Data | 4 | Open |
| BUG-007 | Flight route search rejected all connecting itineraries (cycle guard over-blocked) | Critical | Flight search | 5 | **OPEN — FIXED** |
| BUG-008 | Flight connection minimum-time validation compared against leg departure, not arrival | High | Flight search | 5 | **OPEN — FIXED** |

---

## Bug-001 — Build Failure (Root Cause + Fix)

**Error:**
```
CS0579: Duplicate 'DbContext' attribute
CS0579: Duplicate 'Migration' attribute
CS0111: Type 'CheckInAndNewsletter' already defines a member called 'BuildTargetModel'
```

**Cause:** Two files declare `partial class CheckInAndNewsletter`:
- `Migrations/20260910120000_CheckInAndNewsletter.Designer.cs`
- `Migrations/20260910200340_CheckInAndNewsletter.Designer.cs`

**Fix applied:** Orphaned designer `Migrations/20260910120000_CheckInAndNewsletter.Designer.cs` deleted.

**Resolution status:** FIXED (pending rebuild verification).

---

## Bug Ledger Rules

1. Every fix must have a reproducible test.
2. Phase reports + TODO ledger update after each phase.
3. Phase incomplete â€” not declared complete.

---

## Phase 20 â€” Residual repair

| ID | Title | Severity | File / Area | Status | Evidence |
|---|---|---|---|---|---|
| BUG-009 | Dedicated flight search could not reveal the Return date when switching to round trip (container was conditionally rendered) | High | `Views/Flight/Search.cshtml`, `wwwroot/js/site.js` | **FIXED** | `applyTripFields(trip)` now toggles both `data-trip-field` containers (ReturnDate for round trip, RangeEndDate for one way); initialization respects the `TripType` hidden input |
| BUG-010 | Round-trip bookings did not persist normalized `ItineraryLeg` rows (Status/Ticket only saw the primary flight) | High | `Services/ReservationService.cs` | **FIXED** | `CreateAsync_RoundTrip_PersistsItineraryLegRows`, `CreateAsync_Connecting_PersistsOrderedItineraryLegRows` (new) |
| BUG-011 | TicketOptions did not list every leg of a connecting or round-trip journey | Medium | `Views/Booking/TicketOptions.cshtml` | **FIXED** | "Journey legs" list (route/date/times); connecting total only |
| BUG-012 | Duplicate city names ambiguous in datalist/suggestion chips | Medium | `Views/Flight/Search.cshtml`, `Views/Home/Index.cshtml` | **FIXED** | Datalist labels "City (State)"; suggestion chips submit `OriginCityId`/`DestinationCityId`; homepage dropdown labels "City (State)" |
| BUG-013 | Logout was GET-accessible without antiforgery; Admin layout logout was a GET anchor | Critical | `Controllers/AccountController.cs`, `Areas/Admin/Views/Shared/_AdminLayout.cshtml` | **FIXED** | `[HttpPost, ValidateAntiForgeryToken]` on `AccountController.Logout`; Admin layout uses a POST form; `Logout_IsPostOnlyWithAntiforgery` test |
| BUG-014 | Admin contrast failures (.admin-user small, .admin-panel .data-table th) | High | `wwwroot/css/admin.css` | **FIXED** | `.admin-user small` uses a light muted color on the dark sidebar; `.admin-panel .data-table th` text is light on the dark header; `.admin-body .hint` uses `--secondary-ink` |
| BUG-015 | `.site-nav` fixed at top overlapped `.av-top-strip` in document flow | Medium | `wwwroot/css/navbar.css`, `wwwroot/css/base.css` | **FIXED** | `.site-nav` changed to `position:sticky;top:0` (no negative margins); `main` nav offset padding removed |
| BUG-016 | Misleading marketing claims (24/7 support, support phone, `.example` emails, "Best-price promise", "4.9 guest rating", PCI-DSS/GDPR compliance claim, "ZERO RISK") | Medium | Public views | **FIXED** | Views cleaned; realistic wording retained |
3. Phase incomplete → not declared complete.

---

## Phase 21 - Final remediation

| ID | Title | Severity | File / Area | Status | Evidence |
|---|---|---|---|---|---|
| BUG-017 | TicketOptions did not populate ViewBag.Legs (connecting) / ViewBag.ReturnFlight (round trip); error re-renders showed only outbound | High | Controllers/BookingController.cs | **FIXED** | PopulateJourneyViewDataAsync on every render path; server-side re-validation |
| BUG-018 | Round-trip validation missing route/same-flight/date checks | High | BookingController.cs, ReservationService.cs | **FIXED** | CreateAsync rejects same flight, non-swapped route, wrong date, no inventory |
| BUG-019 | Round-trip reschedule left ItineraryLeg rows on old flights | High | ReservationService.cs | **FIXED** | RescheduleRoundTripAsync syncs ItineraryLeg + leg-id strings; RescheduleRoundTrip_UpdatesItineraryLegs test |
| BUG-020 | Overnight arrival treated as same-day | High | Models/Entities.cs, FlightSearchService.cs, ReservationService.cs | **FIXED** | Flight.Arrival adds a day when ArrivalTime < DepartureTime; used everywhere |
| BUG-021 | API search resolved duplicate city names ambiguously | Medium | ApiControllers.cs, DTOs/ApiDtos.cs | **FIXED** | CityId authoritative; ambiguous names rejected |
| BUG-022 | API charge trusted caller amount | Critical | ApiBookingControllers.cs | **FIXED** | Server-computed outstanding payable; under/over rejected |
| BUG-023 | Admin override updated one leg only | High | ReservationService.cs, Admin Bookings/ApiAdminControllers | **FIXED** | OverrideStatusAsync group-aware; both controllers delegate |
| BUG-024 | MVC Reports used JWT policy while area uses session auth | High | ReportsController.cs | **FIXED** | Session AdminAuthorize(Admin, Clerk); ReportsController_UsesSessionAdminGate test |