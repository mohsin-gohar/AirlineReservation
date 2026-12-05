# Phase 25 — Booking Validation Report

**Branch:** `phase25-complete-project`
**Date:** 2026-12-05

## TicketOptions alignment (fixed)
`Controllers/BookingController.TicketOptions()` now matches `ReservationService`:
- return flight must differ from onward;
- return departs from onward destination and arrives at onward origin (reverse route);
- return departs **after the onward leg actually arrives** using overnight-aware `Flight.Arrival` (was `> flight.Departure`);
- return must fall on the **exact requested return date** (was unvalidated);
- return status `Scheduled`, departure in the future, cabin inventory available.

Invalid selections clear the stale return, drop the draft return fields, and redirect to `Create` — the review screen never renders a journey the service will reject.

## Tests
`Phase25TicketOptionsAlignmentTests`: rejects return before overnight arrival; rejects wrong return date; accepts valid round trip.

## Verified by inspection
One-way/connecting/round-trip validation, passenger manifest, cabin normalization, seat inventory, fare authority (server-side), duplicate-flight rejection, 14-day block, session draft preservation.