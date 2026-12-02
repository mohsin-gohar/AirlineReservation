# Project Review and Monitoring Report

## Review 1 — Baseline
- Branch `submission/aptech-final` at `c2b7d0a`; tree clean; build 0/0; 22/22 tests.

## Review 2 — Financial correctness
- Identified round-trip refund over-refund (per-leg sum double counts return fare).
- Fixed to percentage of actual net charge; SkyMiles reversed proportionally.
- Added tests: partial (50%), zero, proportional miles.

## Review 3 — Lifecycle & search
- Whole-itinerary hold expiry groups legs by ItineraryId.
- Search single-date no longer leaks next-day; stopover shows city name; serviced = scheduled/future; duplicate city names allowed.
- Added tests for each.

## Review 4 — Registration & notifications
- Registration persists all fields, masks payment, SkyMiles=0.
- SMTP adapter added; logging adapter clearly marked PREVIEW (never claims delivery).

## Review 5 — Final
- Build 0/0; 33/33 tests. SQL Server/CI/E2E not executed (environment limits) — see Final Checklist.

## Monitoring
- No known critical financial/itinerary bug remains in the executed (in-memory) test scope.
- Residual risk: SQL Server migration and real SMTP delivery are unverified here.