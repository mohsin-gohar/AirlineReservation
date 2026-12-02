# Project Plan

## Phases

| Phase | Scope | Status |
|---|---|---|
| 1–11 | Core build, payments, notifications, concurrency | Done |
| 12 | Booking-state integrity, cabin-aware fares, a11y | Done |
| 13 | Production hardening, RBAC, rate limiting, API DTOs | Done |
| 14 | Aero Luxe UI/UX redesign | Done |
| 15 | Login UI fix, round-trip booking | Done |
| 16 | Documentation package | Done |
| 17 | Aptech compliance: refund/SkyMiles correctness, whole-itinerary lifecycle, registration fields, search defects, SMTP, tests, docs | **This phase** |

## Schedule (relative)

1. Verify baseline (branch, HEAD, build, tests).
2. Fix financial correctness (refund double-count, SkyMiles).
3. Whole-itinerary lifecycle (expiry, confirm, cancel).
4. Registration & search defects.
5. Notifications (SMTP adapter).
6. Tests (unit + scenario).
7. Documentation & packaging.
8. Final verification & commit.

## Roles
- Principal .NET Architect / Senior Developer / QA Engineer / Aptech Compliance Reviewer.

## Risk
- SQL Server / CI / real-device E2E cannot be executed in this environment — see Final Checklist for honest status.