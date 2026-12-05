# Phase 25 — Test Evidence

**Branch:** `phase25-complete-project`
**Date:** 2026-12-05

## Commands (actual)
```
dotnet clean AirlineReservation.sln
dotnet restore AirlineReservation.sln
dotnet build AirlineReservation.sln --no-restore --nologo   -> Build succeeded, 0 Warnings, 0 Errors
dotnet test  AirlineReservation.sln --no-build --nologo     -> Passed! Failed: 0, Passed: 86, Total: 86
dotnet ef migrations has-pending-model-changes              -> No changes since last migration
git diff --check                                            -> clean
```

## New tests this phase (7)
`Phase25ApiSafetyTests` (4): AdminFlights_List_DoesNotLeakNavigationGraph; AdminBookings_List_DoesNotLeakFlightNavigation; AdminBookings_Get_MasksCardAndOmitsNavigation; AdminPaymentOperations_PendingAndReconcile.
`Phase25TicketOptionsAlignmentTests` (3): RejectsReturnBeforeOvernightOnwardArrival; RejectsReturnOnWrongDate; AcceptsValidRoundTrip.

## E2E
Playwright Chromium: 20+ page loads, login/logout normal click, mobile nav, 8 viewports, 0 console errors. Screenshots in `AUDIT/evidence/screenshots/`.

## Not tested
SQL Server, real payment, SMTP delivery, axe-core, full booking E2E.