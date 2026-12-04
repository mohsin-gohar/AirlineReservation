# Phase 21 — Final Remediation Report

> **HISTORICAL REPORT** — superseded by Phase 23. Test counts (52) are historical and not current.

- **Branch:** `phase21-final-remediation`
- **Base commit:** `92aaa54cc1e63cfeb9d74cad90e2727f7bcfcb2a` (phase20-repair)
- **Stack:** .NET 8 / ASP.NET Core MVC / Razor / EF Core / SQL Server (unchanged)
- **Build:** `dotnet build AirlineReservation.sln --no-restore --nologo` → Build succeeded, **0 Warning(s), 0 Error(s)**
- **Tests:** `dotnet test AirlineReservation.sln --no-build --nologo` → **Passed: 52, Failed: 0, Total: 52**

This report records every finding checked, every confirmed defect fixed, files changed, tests added and the honest
status of each area. Items that could not be executed in this environment are marked **NOT TESTED / BLOCKED**, never
COMPLETE.

## 1. Findings re-validated and fixed

| # | Finding | Status | Evidence |
|---|---|---|---|
| A | TicketOptions did not populate `ViewBag.Legs` (connecting) or `ViewBag.ReturnFlight` (round trip); error re-renders showed only the outbound leg | **COMPLETE** | `BookingController.PopulateJourneyViewDataAsync` now populates ordered legs, the return flight and return alternatives on every render path (GET, passenger-error re-render, unavailable-return re-render); TicketOptions re-validates every leg/return flight server-side |
| B | Round-trip validation incomplete (return date/route/same-flight/inventory) | **COMPLETE** | `Create` and `ReservationService.CreateAsync` reject a return that is the same flight, does not swap origin/destination, is not scheduled, is in the past, or lacks inventory; return date must equal the requested date when known |
| C | Round-trip reschedule left normalized `ItineraryLeg` rows pointing at the old flights | **COMPLETE** | `RescheduleRoundTripAsync` updates both `Booking` rows, every `ItineraryLeg.FlightId`, and `Itinerary.OnwardLegIds`/`ReturnLegIds` |
| D | Overnight / midnight-crossing arrival computed as same-day | **COMPLETE** | `Flight.Arrival` (new computed property) adds a day when `ArrivalTime < DepartureTime`; used by `FlightItinerary.ArrivalDateTime`, `FlightSearchService` connection checks and `ReservationService` connecting validation |
| E | Duplicate city names resolved ambiguously (text-only API) | **COMPLETE** | `FlightSearchRequest` gains `OriginCityId`/`DestinationCityId`; API prefers the stable id and rejects ambiguous duplicate names; MVC search already resolves by id first |
| F | API charge accepted a caller-supplied amount | **COMPLETE** | `PaymentController.Charge` computes the authoritative outstanding payable (booking total − completed charges + refunds, group-aware) and rejects under/over payment and non-chargeable bookings; idempotency and ownership retained |
| G | Admin status override updated one leg only | **COMPLETE** | New `ReservationService.OverrideStatusAsync` (group-aware cancel/reinstate, refund + SkyMiles via the shared cancellation path, actor logged); both MVC and API admin controllers delegate to it |
| H | MVC Reports used `[Authorize(Policy="AdminClerk")]` while the area uses session auth | **COMPLETE** | `ReportsController` now uses `[AdminAuthorize(UserRole.Admin, UserRole.Clerk)]` |
| L | Demo flights seeded in the past / 2030 | **COMPLETE (existing)** | `DbInitializer.EnsureDemoFlightsInHorizonAsync` is idempotent, only touches past flights with no active bookings, and is gated to in-memory or `Seed:DemoFlights=true` |

## 2. Files changed

- `Models/Entities.cs` — `Flight.Arrival` / `ArrivalDate` computed properties.
- `Models/Itineraries.cs` — `FlightItinerary.ArrivalDateTime` uses `Flight.Arrival`.
- `Services/FlightSearchService.cs` — connection/stopover calculations use `Flight.Arrival`.
- `Services/ReservationService.cs` — round-trip route/same-flight validation; connecting uses `Arrival`; `RescheduleRoundTripAsync` syncs `ItineraryLeg` rows; new `OverrideStatusAsync`.
- `Controllers/BookingController.cs` — `PopulateJourneyViewDataAsync`; TicketOptions re-validation + view data; Create/PassengerDetails round-trip validation and error re-render view data.
- `Controllers/ApiControllers.cs` — API search prefers CityId, rejects ambiguous names.
- `Controllers/ApiBookingControllers.cs` — server-computed payable, under/over-payment rejection.
- `DTOs/ApiDtos.cs` — `FlightSearchRequest` city-id fields.
- `Areas/Admin/Controllers/BookingsController.cs` — delegates override to the shared service.
- `Areas/Admin/Controllers/ApiAdminControllers.cs` — delegates override to the shared service.
- `Areas/Admin/Controllers/ReportsController.cs` — session-based admin gate.
- `AirlineReservation.Tests/Phase21RemediationTests.cs` — 6 new regression tests.
- `README.md` — test count 42 → 52 and coverage summary.

## 3. Tests added (Phase 21)

1. `Flight_Arrival_CrossesMidnight_And_SameDay` (D)
2. `CreateAsync_RoundTrip_WrongDirection_Rejected` (B)
3. `CreateAsync_RoundTrip_SameFlight_Rejected` (B)
4. `RescheduleRoundTrip_UpdatesItineraryLegs` (C)
5. `OverrideStatus_ActiveToCancelled_CancelsWholeGroup` (G)
6. `ReportsController_UsesSessionAdminGate` (H)

Full suite: **52 passed / 0 failed** (46 from earlier phases + 6 new).

## 4. Verification not executed (honest status)

- **Browser E2E / responsive screenshots:** NOT TESTED — no browser automation is available in this environment.
- **SQL Server migration:** NOT TESTED — no SQL Server instance is available; see `19-Database-Setup-and-Migration-Guide.md`.
- **GitHub Actions CI:** NOT RUN — pushing is not permitted in this task; no workflow run is claimed.
- **Real payment / SMTP:** NOT TESTED — sandbox/log adapters only; production fail-closed check retained.

## 5. Remaining blockers

See `AUDIT/PHASE_21_REMAINING_BLOCKERS.md`.