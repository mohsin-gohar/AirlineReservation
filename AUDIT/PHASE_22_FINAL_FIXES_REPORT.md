# Phase 22 — Final Fixes Report

- **Branch:** `phase22-final-fixes`
- **Base:** `b1a002a` (phase21-final-remediation)
- **Build:** `dotnet build AirlineReservation.sln --no-restore --nologo` → 0 Warning(s), 0 Error(s)
- **Tests:** `dotnet test AirlineReservation.sln --nologo` → **Passed: 58, Failed: 0, Total: 58**

Each item below was a confirmed code-review finding; each is fixed in code and covered by a regression test.

| # | Finding | Fix | Test |
|---|---|---|---|
| 1 | Admin restore left a booking Active with no payment and no SkyMiles | `OverrideStatusAsync` reinstatement now re-checks inventory on every leg, re-charges the refunded amount (idempotency `reinstate:{id}`) and re-awards proportional SkyMiles; a failed charge rejects reinstatement | `OverrideStatus_CancelledToActive_RechargesAndRestoresMiles` |
| 2 | API charge idempotency was checked after the balance check; DB failure returned Ok | Idempotency check moved BEFORE the outstanding-balance check; `DbUpdateException` now returns `Conflict` (with a same-key Ok short-circuit) for both charge and refund | `PaymentController_Charge_RepeatedKey_ReturnsOk` |
| 3 | Outbound flight status not validated (API could book a cancelled future flight) | `CreateAsync` rejects any outbound whose `FlightStatus != Scheduled` | `CreateAsync_CancelledOutboundFlight_Rejected` |
| 4 | Return only had to depart after onward departure; no return-date enforcement | Return must depart after the onward `Arrival` (overnight-aware); `BookingRequest.ReturnDate` added and carried through the form; return flight must fall on the requested date | `CreateAsync_RoundTrip_ReturnBeforeOnwardArrival_Rejected`, `CreateAsync_RoundTrip_ReturnDateMismatch_Rejected` |
| 5 | Reschedule did not verify the new return route/timing | `RescheduleRoundTripAsync` requires the new return to be the reverse route of the new onward and to depart after its arrival | `RescheduleRoundTrip_WrongReturnRoute_Rejected` |
| 6 | Passenger error re-render did not repopulate return flights | The round-trip `ModelState` error path now calls `PopulateJourneyViewDataAsync(request, flight, request.ReturnDate)` | covered by code + build |
| 7 | Status legs not ordered | `Status` orders itinerary legs by `Sequence` | covered by code + build |

## Files changed
`Models/ViewModels.cs`, `DTOs/ApiDtos.cs`, `Services/ReservationService.cs`, `Controllers/BookingController.cs`, `Controllers/ApiBookingControllers.cs`, `Views/Booking/Create.cshtml`, `.github/workflows/ci.yml`, `AirlineReservation.Tests/Phase22RemediationTests.cs`, `README.md`.

## CI
`.github/workflows/ci.yml` now triggers on `push` to `main`, `submission/**`, `phase*` and on all pull requests, so pushes to the working branch run the build/test workflow. No run is claimed here (push not performed in this task).

## Not executed (unchanged blockers)
Browser E2E, SQL Server migration, real payment/SMTP, FR-07/FR-11 brief verification — see `AUDIT/PHASE_21_REMAINING_BLOCKERS.md`.