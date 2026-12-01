# PHASE 6 — REPORT: Booking, Blocking and Confirmation

**Phase:** 6 of 16
**Status:** COMPLETE

---

## Phase 6 Objectives

- Inventory safety: prevent seat overselling under concurrency.
- Atomic operations: booking + payment + notification + seat decrement in one transaction.
- Duplicate protection: no double confirm / double cancel / double charge.

---

## Changes Implemented

### 1. Optimistic concurrency on flight inventory

- `Models/Entities.cs` — `Flight.RowVersion` (`byte[]`) added as concurrency token.
- `Data/ApplicationDbContext.cs` — `Property(x => x.RowVersion).IsRowVersion()` configured.
- `Migrations/20261201143615_Phase6SeatConcurrency.cs` — migration adds SQL Server `rowversion` column to `Flights`; snapshot regenerated.
- Parallel bookings on the last seats now conflict instead of overselling.

### 2. Conflict handling (reservation service)

- `Services/ReservationService.cs`:
  - `CreateAsync` — `DbUpdateConcurrencyException` caught; returns a friendly "inventory changed, retry search" conflict instead of a 500 or oversell.
  - `ConfirmAsync` — catches concurrency conflicts so a stale blocked hold cannot be double-confirmed/double-charged.
  - `CancelAsync` — catches conflicts during seat release; no partial refund without the seat release.
- All writes remain a **single `SaveChangesAsync`**, so booking + payment + notification + SkyMiles + seat decrement are one atomic transaction.

### 3. Atomic reschedule

- `Controllers/BookingController.cs` — reschedule release-and-rebook seat swap merged into one `SaveChangesAsync` (previously two separate transactions), with concurrency conflict → TempData error + redirect.

### 4. Duplicate protection (verified)

- `ConfirmAsync` filters on `BookingStatus == Active` and `BookingType == Blocked`, then flips type and assigns confirmation number — double confirm rejected.
- `CancelAsync` filters on `BookingStatus == Active` and flips to `Cancelled` — double cancel/refund rejected.
- Unique filtered indexes on `BlockingNumber` and `ConfirmationNumber` remain in place.

---

## Verification

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj` | ✅ 0 Warnings, 0 Errors |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | ✅ 7/7 Passed |
| EF migration generated (no pending model changes) | ✅ `Phase6SeatConcurrency` |
| Migration generated without production DB access | ✅ |

---

## Completion Criteria

- [x] Seat inventory cannot oversell (concurrency safe).
- [x] Booking writes are atomic.
- [x] Duplicate actions rejected safely.

---

## Handover Notes (to Phase 7)

- BUG-006 (historical seed dates → empty search results) still open; Phase 7 can own seed/reference-data refresh.
- Multi-leg / round-trip booking pairing still open from Phase 5; Phase 7 may own itinerary-aware booking persistence.
- E2E browser verification of booking lifecycle remains pending.
