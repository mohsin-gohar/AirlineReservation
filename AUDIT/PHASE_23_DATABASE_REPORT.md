# Phase 23 — Database Report

**Branch:** `phase23-complete-remediation`
**Base:** `815a0edc46523bceb02511a8bbc58c6b59d0eaa5`

## Model vs snapshot
- Added entity `LifecycleOperation` (table `LifecycleOperations`):
  - `LifecycleOperationId` (int, identity, PK)
  - `OperationKey` (nvarchar(450), required, unique index)
  - `OperationType` (int)
  - `BookingId` (int?, index with OperationType)
  - `ReversesOperationId` (int?, self-FK, SetNull)
  - `MilesReversed` (int)
  - `CreatedAt` (datetime2)
- Migration `20261204112701_Phase23LifecycleOperations` generated.
- `dotnet ef migrations has-pending-model-changes` → **No changes** (snapshot consistent).
- Design-time factory `Data/ApplicationDbContextDesignTimeFactory.cs` added (placeholder connection string, design-time only).

## Existing schema (verified by inspection)
- Unique indexes: `Users.Email`, `Flights.FlightNumber`, `Payments.IdempotencyKey`, `Bookings.BlockingNumber`/`ConfirmationNumber` (filtered), `NewsletterSubscriptions.Email`.
- Decimal precision: `Flights.TicketPrice`, `Bookings.TotalPrice` = (18,2).
- FK delete behaviors: Restrict for city/airport/route; Cascade for booking children; SetNull for new self-FK.
- Itinerary legs: `(ItineraryId, Sequence)` index; `FlightId` index.

## Not tested (environment-dependent)
- SQL Server migration execution (empty DB, fresh migrations, seed, upgrade, restart, idempotent startup) — **NOT TESTED** (no SQL Server instance).
- Exact commands for a real run:
  - `dotnet ef database update --project AirlineReservation --startup-project AirlineReservation`
  - `dotnet ef migrations script --idempotent`

## Verdict
Model and snapshot are consistent; migration added. Runtime schema validation on SQL Server remains unverified.