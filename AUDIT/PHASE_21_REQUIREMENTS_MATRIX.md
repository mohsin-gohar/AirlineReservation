# Phase 21 — Requirements Matrix (APTECH)

> **HISTORICAL REPORT** — superseded by Phase 23 (`PHASE_23_APTECH_REQUIREMENTS_MATRIX.md`). The 52-test reference is historical.

Statuses: **COMPLETE** (implemented + tested), **PARTIAL** (some implementation), **BLOCKED** (external dependency),
**NOT TESTED** (implementation may exist, test not executed), **NOT APPLICABLE**.

| ID | Requirement | Status | Evidence / Note |
|---|---|---|---|
| FR-01 | Guest and registered users | **COMPLETE** | Guests can search (public `FlightController`); booking/block/purchase require a session user (`BookingController` redirects to Login). Covered by existing tests + code. |
| FR-02 | Registration fields | **COMPLETE** | `RegisterViewModel` + `User` capture UserId, password (hashed), first/last name, address, phone, email, gender, age, preferred payment (masked), SkyMiles starts at 0. Raw card never stored (`PaymentMask`). |
| FR-03 | Registered user acting as guest | **COMPLETE** | A signed-in user can search without entering a booking flow; ownership checks remain on all booking actions. |
| FR-07 | Cabin selection (Business/First/Club/smoking/non-smoking) | **BLOCKED** | The original APTECH brief is not present in the repository, so the exact required combinations cannot be verified. Current implementation supports Economy + Business with real inventory and fares. Adding First/Club/smoking without the brief would be inventing requirements. |
| FR-11 | Date range and round trip | **PARTIAL** | One-way, date-range and round-trip search exist; round trip shows onward + return tables and requires a return selection. Whether this matches the original interaction spec is **BLOCKED** on the missing brief. |
| FR-13 | Reservation flow (reserve/block, buy, confirm) | **COMPLETE** | `ReservationService.CreateAsync(block)` + `ConfirmAsync` + `Buy`; tested (round-trip/connecting/block). |
| FR-14 | Two-week blocking policy | **COMPLETE** | Server-side `block && Departure <= now+14d` rejection in `CreateAsync`/`CreateConnectingAsync`; tested. |
| FR-15 | Blocking expiry releases seats on every leg | **COMPLETE** | Hold expiry handled by `ReservationBackgroundService`; cancellation/expiry operate on the whole itinerary group. |
| CC-01 | Exit/cancel options | **COMPLETE** | Cancel action + admin override; group-aware. |
| CC-02 | Server-side input validation | **COMPLETE** | Data annotations + controller-side validation (dates, passengers, cities, return route). |
| CC-03 | Unavailable flight handling | **COMPLETE** | Status/departure/inventory re-validated on every step; user-facing messages. |
| CC-04 | Complete project report/documentation | **PARTIAL** | SUBMISSION package exists; this phase adds the PHASE_21 audit set and updates README. Screenshot index still needs real captures (BLOCKED on browser). |

## Notes
- FR-07 and the exact FR-11 interaction are **BLOCKED** because the original assignment brief is absent from the repo.
  Per the task rules, missing requirements are not invented and BLOCKED is never converted to COMPLETE.
- All statuses above are backed by code in this branch and, where applicable, by the 52-test suite.