# Phase 25 — Database Report

**Branch:** `phase25-complete-project`
**Date:** 2026-12-05

## Model/snapshot
- `dotnet ef migrations has-pending-model-changes` → **No changes since last migration.**
- New indexes: `LifecycleOperations.OperationKey` unique, `(BookingId, OperationType)`; `PaymentOperations.OperationKey` unique, `CorrelationId`, `(BookingId, Status)`; `Amount` precision (18,2).
- FK behaviors, decimal precision, RowVersion, itinerary `(ItineraryId, Sequence)` unchanged and consistent.

## Not tested (environment)
- No SQL Server instance (`sqlservr.exe` absent; no MSSQL service). Migration execution, seed, upgrade, rollback **NOT TESTED**.
- Verification workflow for a SQL Server environment:
  1. `dotnet ef database update --project AirlineReservation --startup-project AirlineReservation`
  2. Inspect tables/indexes/seed.
  3. Run relational integration tests.
  4. Repeat update for idempotency.