# Phase 21 — Test Evidence

> **HISTORICAL REPORT** — superseded by Phase 23 (`PHASE_23_TEST_EVIDENCE.md`). The 52-test count is historical.

## Environment
- .NET SDK 8.0.428
- Windows, x64
- In-memory EF Core provider for tests (no SQL Server required)

## Exact commands and results

```
dotnet clean AirlineReservation.sln
  → Build succeeded. 0 Warning(s) 0 Error(s)

dotnet restore AirlineReservation.sln
  → All projects are up-to-date for restore.

dotnet build AirlineReservation.sln --no-restore --nologo
  → Build succeeded. 0 Warning(s) 0 Error(s)

dotnet test AirlineReservation.sln --no-build --nologo
  → Passed! - Failed: 0, Passed: 52, Skipped: 0, Total: 52
```

## Test inventory (52 total)

Earlier phases (46): booking creation, cancellation/refund (partial/zero policies), SkyMiles proportionality,
connecting multi-leg (reserve/cancel/min-connection), atomic round-trip rescheduling, ledger revenue, search date
boundaries, stopover names, serviced-city detection, duplicate city names, overnight flights, homepage id search,
payment masking, registration, security headers, logout POST + antiforgery, round-trip/connecting ItineraryLeg
persistence, FlightResults round-trip ReturnDate validation.

Phase 21 additions (6):
1. `Flight_Arrival_CrossesMidnight_And_SameDay`
2. `CreateAsync_RoundTrip_WrongDirection_Rejected`
3. `CreateAsync_RoundTrip_SameFlight_Rejected`
4. `RescheduleRoundTrip_UpdatesItineraryLegs`
5. `OverrideStatus_ActiveToCancelled_CancelsWholeGroup`
6. `ReportsController_UsesSessionAdminGate`

## Not executed (environment-dependent)
- Browser/Playwright E2E and responsive screenshots — **NOT TESTED** (no browser automation available).
- SQL Server clean migration — **NOT TESTED** (no SQL Server instance).
- GitHub Actions run — **NOT RUN** (push not permitted).
- Real SMTP / real payment gateway — **NOT TESTED** (sandbox/log adapters only).