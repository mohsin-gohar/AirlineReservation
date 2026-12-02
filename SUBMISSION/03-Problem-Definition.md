# Problem Definition

Airline reservation is a time-critical, inventory-sensitive and financially sensitive process. Manual or spreadsheet-based reservation leads to:

- **Overselling** — two agents selling the same seat.
- **Inconsistent pricing** — quoted fare differing from charged fare.
- **Broken journeys** — round-trip or connecting trips cancelled/refunded only partially.
- **No audit trail** — no record of who booked, changed or cancelled what.

## Problem Statement

Design and implement a web-based Airline Reservation System that lets guests and registered members search operational flights (direct and connecting), select a cabin, hold or purchase a complete journey (one-way, round-trip, multi-leg), and manage that journey (confirm, cancel, reschedule) as a single unit — with correct inventory, pricing, refunds, SkyMiles and notifications — and provides administrators with tools to manage flights, users and reports.

## Objectives

1. Correct, atomic seat inventory across every leg of a journey.
2. A single source of truth for fares so the quote equals the charge.
3. Whole-journey lifecycle integrity (no half-cancelled round trips).
4. Server-side validation and role-based access control.
5. Full academic documentation and reproducible setup.