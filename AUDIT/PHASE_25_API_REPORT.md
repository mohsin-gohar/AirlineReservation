# Phase 25 — API Report

**Branch:** `phase25-complete-project`
**Date:** 2026-12-05

## Changes
- `AdminFlightController`: List/Create/Update/Seats now return `FlightResponse` (no `Schedules→Fares`, no `RowVersion`).
- `AdminBookingController`: List/Get/Override return `BookingResponse` (+ masked `PaymentResponse`, passenger projection) — no `Flight` navigation.
- `AdminReportsController.VacantSeats`: projected `FlightResponse`.
- New `AdminPaymentOperationController` (Admin-only): pending-reconciliation list + idempotent reconcile.
- `PaymentController` Charge/Refund: durable `PaymentOperation` state machine + detail comparison (amount **and** transaction type) on replay.

## Tests
`Phase25ApiSafetyTests` (4): no navigation leakage in flights/bookings, masked card, reconciliation visibility + idempotent resolve.

## Not tested
- Live JWT/IDOR against a running host with real tokens (unit-level ownership checks only).