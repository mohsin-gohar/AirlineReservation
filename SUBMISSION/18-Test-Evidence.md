# Phase 18 — Test Evidence

## Build / test commands (actually executed)
```
dotnet clean AirlineReservation.sln            -> Build succeeded, 0 Warning(s), 0 Error(s)
dotnet restore AirlineReservation.sln          -> All projects up to date
dotnet build AirlineReservation.sln --no-restore --nologo -> Build succeeded, 0 Warning(s), 0 Error(s)
dotnet test  AirlineReservation.sln --no-build --nologo   -> Passed! Failed: 0, Passed: 58, Total: 58
```

## Test inventory (58)
Phase 13/17/18/20/21/22 combined. Key Phase 18 additions:
- `HomepageSearch_ById_ResolvesAndReturnsResults` — homepage ID search no longer fails required-text validation.
- `HomepageSearch_AmbiguousText_ReturnsSuggestions` — duplicate city names return suggestions.
- `RoundTrip_Reschedule_MovesBothLegsAtomically_WithInventoryAndFareDifference` — both legs move, seats restored/reserved, delta charged.
- `RoundTrip_Reschedule_Rejected_WhenReturnFlightMissing` — no single-leg move.
- `Connecting_Reschedule_IsRejected` — connecting not rescheduled as round trip.
- `Revenue_FromLedger_NotInflatedByPerLegBookingTotals` — ledger net revenue ≠ naive per-leg sum.

## Not executed (honest)
- SQL Server fresh-DB migration: NOT RUN (no SQL Server instance).
- MVC integration via WebApplicationFactory: NOT ADDED (test project has no Mvc.Testing; avoided network dependency). Form binding is enforced by `[Bind(Prefix="Request")]` and verified by code inspection + build.
- Browser smoke / responsive / console: NOT RUN (no browser automation).
- Real SMTP / real payment: NOT RUN (no credentials / no adapter).