# Phase 18 — Final Compliance Report

Branch: `submission/aptech-compliance-final`
Baseline HEAD inspected: `01bbfd2d`
Stack: .NET 8 / ASP.NET Core MVC / Razor / EF Core / SQL Server (unchanged).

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