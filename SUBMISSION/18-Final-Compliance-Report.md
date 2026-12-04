# Phase 18 — Final Compliance Report

Branch: `submission/aptech-compliance-final`
Baseline HEAD inspected: `01bbfd2d`
Stack: .NET 8 / ASP.NET Core MVC / Razor / EF Core / SQL Server (unchanged).

## Final remediation pass (this submission)
| Area | Change | Evidence |
|---|---|---|
| Status e-ticket | `BookingController.Status` now loads the booking's itinerary legs (each leg's flight and cities) and `Views/Booking/Status.cshtml` lists every leg (sequence, route, times, stopovers) instead of claiming "non-stop" | code + clean build |
| `SeedDate` | Removed the unused private field in `ApplicationDbContext` (CS0169) | clean build (0 warnings) |
| CSS | Invalid `rgba(var(--token), a)` patterns rewritten as literal `rgba(r,g,b,a)` in admin.css, booking.css, extras.css, motion.css, navbar.css | static inspection |
| Admin contrast | `.admin-user small` on the dark sidebar now uses a light muted color | static inspection |
| Profile preferred card | `ProfileController.Update` masks the preferred card via `PaymentMask.Mask` (never persists a raw card) | code |
| Home trip tabs | Homepage search keeps a single trip-type tab block; the Return date field is gated by `data-trip-field="ReturnDate"` | view + `wwwroot/js/site.js` |
| Connecting legs | `Views/Booking/Create.cshtml` posts every ordered `LegFlightIds` hidden input for connecting journeys | view |

Final verification (Phase 23): `dotnet build AirlineReservation.sln` -> Build succeeded, 0 Warning(s), 0 Error(s); `dotnet test AirlineReservation.sln --no-build` -> Passed! Failed: 0, Passed: 74, Total: 74.

> Historical note: earlier lines in this file referenced 52 tests (Phase 21 state); the current authoritative count is 74 (see `PHASE_23_FINAL_COMPLIANCE_REPORT.md`).

## Implemented and tested (executed here)
| Area | Change | Evidence |
|---|---|---|
| A. Homepage search | `OriginText`/`DestinationText` no longer `[Required]`; controller resolves by `OriginCityId`/`DestinationCityId` first, else text (ambiguity preserved) | `HomepageSearch_ById_ResolvesAndReturnsResults`, `HomepageSearch_AmbiguousText_ReturnsSuggestions` |
| B. Connecting form binding | `PassengerDetails([Bind(Prefix="Request")] BookingRequest)` binds the tuple's `Request.*` fields; ordered `LegFlightIds` preserved; every leg re-validated server-side | `ConnectingBooking_*` (Phase 17) |
| C. Round-trip reschedule | New `ReservationService.RescheduleAsync` moves BOTH legs atomically (inventory + fare difference + new reference); connecting rejected; single leg never moved alone | `RoundTrip_Reschedule_MovesBothLegsAtomically_*`, `RoundTrip_Reschedule_Rejected_WhenReturnFlightMissing`, `Connecting_Reschedule_IsRejected` |
| D. Financial reports | MVC + API revenue now from completed PAYMENT LEDGER (charges − refunds), not summed per-leg booking totals | `Revenue_FromLedger_NotInflatedByPerLegBookingTotals` |
| F. Admin provisioning | Demo user removed from `HasData` (no plaintext password in seed/migration); Development creates demo admin at runtime; Production provisions from `Admin:Email`/`Admin:Password` | `Phase18SecureAdminProvisioning` migration |
| G. Payment provider | Arbitrary `Payment:Provider` no longer satisfies Production; Production fails clearly unless an implemented provider is named; sandbox never registered in Production | code + guard |
| H. API parity | `BookingRequestDto` supports `ReturnFlightId`/`LegFlightIds`; API search uses authoritative `FlightSearchService`; guest blocked by `BookingAccess` policy | code |
| P2. Logout | Sign-out is a POST form with antiforgery | `_Layout.cshtml` |

## Implemented but not independently verified
- SQL Server migration on a fresh isolated DB (no SQL Server instance in this environment).
- Real SMTP delivery (no SMTP credentials).
- Browser/device E2E and responsive/console checks (no browser automation here).
- CI / PR run (no push permitted).

## Partially implemented
- Round-trip reschedule updates the existing booking rows in place (history via `UpdatedAt` + schedule-change notification) rather than creating new version rows.
- Extended cabins (First/Club/smoking) are NOT implemented — inventory is Economy/Business (documented gap).

## Not implemented
- First/Club/smoking cabin inventory with real fare/inventory behaviour.
- Real payment gateway adapter (Production intentionally fails closed).
- Full connecting (>2 legs) online reschedule (rejected with a clear message).

## Blockers to academic submission
- None in the executed scope. SQL Server/CI/browser evidence must be produced on a machine that has them.

## Blockers to production deployment
- No real payment gateway adapter (fails closed by design).
- No real notification provider configured.
- SQL Server migration not executed here.
- Extended cabin classes absent.

---

## Phase 20 — residual repair (this branch)

| Area | Change | Evidence |
|---|---|---|
| Dedicated search round trip | `Views/Flight/Search.cshtml` renders both date containers (`ReturnDate`, `RangeEndDate`) with `data-trip-field`; `wwwroot/js/site.js` extracts `applyTripFields(trip)`, wires trip tabs to it, and initializes from the active tab / `TripType` hidden input | view + JS |
| Round-trip itinerary legs | `ReservationService.CreateAsync` now persists normalized `ItineraryLeg` rows for round-trip legs (sequence 0 = onward, 1 = return, no stopover) and for connecting legs (sequence + stopover city) | `CreateAsync_RoundTrip_PersistsItineraryLegRows`, `CreateAsync_Connecting_PersistsOrderedItineraryLegRows` |
| Status e-ticket legs | Status action loads itinerary legs (flight + cities) and the Status view lists every leg | code + clean build |
| TicketOptions legs | TicketOptions lists every journey leg (route/date/times) and connecting journeys show the combined total only | view |
| Duplicate cities | Search datalist labels include city + state; suggestion chips submit `OriginCityId`/`DestinationCityId`; homepage dropdowns label `CityName (StateOrRegion)` | view |
| Logout | `AccountController.Logout` is `[HttpPost, ValidateAntiForgeryToken]`; Admin layout logout is a POST form | reflection test, layout source |
| Admin contrast | `.admin-user small` uses a light muted color on the dark sidebar; `.admin-panel .data-table th` text is light on the dark header; `.admin-body .hint` uses `--secondary-ink` | static inspection |
| Navbar stacking | `.site-nav` changed from `position:fixed` to `position:sticky;top:0` (no negative margins); `main` nav offset padding removed | CSS |
| Marketing | Removed 24/7 claims, support phone, `.example` emails, "Best-price promise", "4.9 guest rating", "PCI-DSS and GDPR compliant" claim, "ZERO RISK" tag | view source |

Final verification: `dotnet restore AirlineReservation.sln`; `dotnet build AirlineReservation.sln --no-restore --nologo` -> Build succeeded, 0 Warning(s), 0 Error(s); `dotnet test AirlineReservation.sln --nologo` -> Passed! Failed: 0, Passed: 52, Total: 52.

Not executed: browser tests at 1440/1280/1024/768/430/390/375/360px (no browser automation in this environment); SQL Server runtime (unavailable).