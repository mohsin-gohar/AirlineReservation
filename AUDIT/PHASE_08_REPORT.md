# PHASE 08 — REPORT: Cancellation and Rescheduling

**Phase:** 8 of 16
**Status:** COMPLETE

---

## Phase 8 Objectives

- Atomic cancellation and rescheduling flows.
- Refund correctness (policy + net-of-charges bounds, no post-departure refunds).
- Price-difference payment adjustments recorded through the gateway.

---

## Changes Implemented

### 1. Cancellation correctness (`Services/ReservationService.cs`)

- Post-departure cancellation is rejected outright — no refund is issued for a departed flight.
- Refund is capped by **net amount charged** (completed charges minus completed refunds for that booking), so policy percentages can never generate a payment larger than what was actually collected.
- Cancellation remains atomic: booking status, cancellation number, seat release, SkyMiles reversal, gateway refund and payment record are all in one `SaveChangesAsync`.

### 2. Rescheduling price adjustments

- `Controllers/BookingController.cs` and `Controllers/ApiBookingControllers.cs` now settle the fare difference via `IPaymentGateway` before moving seats:
  - Higher fare → gateway charge for the difference.
  - Lower fare → gateway refund for the difference.
  - Deterministic key `resched:{bookingId}:{newFlightId}` prevents duplicate adjustments on retry.
  - Adjustment payment record (amount, type, gateway transaction id, key, failure reason) is saved atomically with the seat swap and itinerary change.
- Blocked holds reschedule without a payment adjustment (no charge has been made yet).

### 3. Tests

- `AirlineReservation.Tests/ReservationServiceTests.cs` — 3 xUnit tests (EF InMemory): post-departure rejection, refund capped at net charge, refund bounded after prior partial refund.

---

## Verification

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | ✅ 0 Warnings, 0 Errors |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | ✅ 14/14 Passed |
| New EF migration required | ❌ None (no entity shape change) |

---

## Completion Criteria

- [x] Cancellation/reschedule writes are atomic.
- [x] Refunds bounded by policy and actual charges.
- [x] Fare differences recorded through the gateway.

---

## Handover Notes (to Phase 9)

- Test project (`AirlineReservation.Tests`) currently lives beside the repo root, not inside it; Phase 13 should relocate it under version control so CI can run it.
- BUG-006 (historical seed dates) and multi-leg/round-trip booking pairing remain open.
- E2E browser verification of cancellation/rescheduling remains pending.
