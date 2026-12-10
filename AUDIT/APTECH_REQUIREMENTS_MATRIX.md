# PHASE 0 — APTECH REQUIREMENTS MATRIX

**Source of truth:** Aptech Airlines Reservation System assignment documents (extracted from attached `IJIWHxlWfoAhgsuH-AirlinesReservationSystem.zip`)

**Status:** Transcribed from recoverable document text — **verbatim re-verification pending**.

---

## 1. Functional Requirements — Functional Coverage Matrix

| # | Aptech Requirement Area | Requirement Summary | Implemented in Repo | Status |
|---|---|---|---|---|
| FR-01 | User Accounts | Guest vs Registered user choice; guest can search but cannot block/buy | `Controllers/AccountController.cs`, `Controllers/BookingController.cs`, `Views/Account/*` | Partial |
| FR-02 | User Accounts | Registration collects: user id, password, first/last name, address, phone, email, sex, age, preferred credit card no; SkyMiles = 0 | `Controllers/AccountController.cs`, `Models/Entities.cs` | Partial |
| FR-03 | User Accounts | Registered user may act as guest (search-only) | `Views/Account/Login.cshtml` flow | Partial |
| FR-04 | Availability | Origin/destination city input; ambiguity handling (multiple same-name cities) | `Controllers/FlightController.cs`, `Views/Flight/Search.cshtml`, `Services/FlightSearchService.cs` | ✅ Implemented |
| FR-05 | Availability | Nearest serviced city suggestion incl. distance | `Services/FlightSearchService.cs`, `Views/Flight/Search.cshtml` | 🟡 Implemented (distance plumbing in place, UI polish pending) |
| FR-06 | Availability | Route selection algorithm; intermediate stopovers; multi-leg itinerary | `Services/FlightSearchService.cs`, `Models/Itineraries.cs`, `Views/Flight/_FlightCard.cshtml` | ✅ Implemented |
| FR-07 | Availability | Class options: business/first/club/smoking/non-smoking via dropdown of all combinations | Booking models / views | 🟡 Partially Implemented (Economy/Business via DB dropdown; full combination matrix pending) |
| FR-08 | Availability | One-way / round trip; departure date calendar-like (no past / no too-far-future); return date | Booking models / views | ✅ Implemented |
| FR-09 | Availability | Return date validation (return >= onward) | Booking flow | ✅ Implemented |
| FR-10 | Availability | Query DB; list flights with flight no, dep time, arr time, duration (TZ change), seats available | `Controllers/FlightController.cs`, `Views/Flight/Results.cshtml` | ✅ Implemented |
| FR-11 | Availability | Date-range searches; round trip = two tables + checkbox per flight | Flight results view | 🟡 Partially Implemented |
| FR-12 | Availability | Price = sum across travel party; cancellation policy table (refund % within date ranges) | Booking creation | ✅ Implemented |
| FR-13 | Reservation | Blocking / reserve / confirm flow | `Controllers/BookingController.cs`, `Services/ReservationService.cs` | Partial |
| FR-14 | Reservation | Two-week booking-blocking policy | Reservation service / background service | Partial |
| FR-15 | Reservation | Blocking expiry, seat release, confirmation before expiry | Background service | Partial |

---

## 2. Cross-Cutting Requirements

| # | Requirement | Area | Status |
|---|---|---|---|
| CC-01 | Exit option available during any process | UX | Partial |
| CC-02 | Server-side input validation, no client-only reliance | Validation | Partial |
| CC-03 | No unavailable flight displayed as bookable | Search | Partial |
| CC-04 | Complete project report + synopsis + code + documentation | Deliverable | Pending |

---

## 3. Requirement-to-Implementation Mapping Notes

- Guest restrictions (FR-01) are the most safety-critical mapping; acceptance requires: *guests can search but cannot block or buy*.
- Financial rules (cancellation percentages, dynamic pricing by advance purchase) must map to booking/payment services.
- Seat inventory rules must map to reservation service + EF Core concurrency.

---

## 4. Verification Status

- [ ] All FR IDs re-verified verbatim against original `.doc` content.
- [ ] Each FR mapped to concrete controller/service/view file paths.
- [ ] Acceptance criteria defined per FR.

## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch 
epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.

## Phase 17 (2026-12-02) — Aptech compliance
Branch `submission/aptech-compliance-final` (from `submission/aptech-final` @ c2b7d0a). Build 0/0; **33/33 tests**.

| FR | Change | Evidence |
|---|---|---|
| FR-02 | Registration collects all fields; SkyMiles=0; payment masked | `AccountController.Register`, `RegisterViewModel`, `Phase17ComplianceTests.Register_*` |
| FR-04 | Duplicate city names allowed (unique index dropped) + migration | `ApplicationDbContext`, `Phase17ComplianceSchema`, `Search_DuplicateCityNames*` |
| FR-05 | Serviced = scheduled/future only; nearest-city fallback | `FlightSearchService.ServicedCityIdsAsync`, `Search_ServicedCities*` |
| FR-06 | Stopover shows city NAME; connecting search date-bounded | `FlightSearchService.BuildItineraryAsync`, `Search_StopoverShowsCityNameNotId` |
| FR-08/09 | Single-date search no longer leaks next-day; inclusive range end | `Search_SingleDate_*`, `Search_RangeEndIsInclusive` |
| FR-12 | Round-trip refund = % of actual charge (no double count); SkyMiles proportional | `ReservationService.CancelAsync`, `RoundTrip_PartialRefund_*`, `RoundTrip_ZeroRefundPolicy_*` |
| FR-15 | Whole-itinerary hold expiry (grouped by ItineraryId) | `ReservationBackgroundService` |
| Reschedule | Blocked tickets rejected | `BookingController.Reschedule` |
| Notifications | Real SMTP adapter + clearly-marked preview/log adapter | `SmtpNotificationDelivery`, `LoggingNotificationDelivery` |

**Not executed (honest):** SQL Server migration run, CI/PR, real SMTP delivery, browser/device E2E. Extended cabin classes (First/Club/smoking) and normalized connecting-booking legs remain gaps (see SUBMISSION/13-Final-Checklist.md).

## Phase 18 (2026-12-03) — Final compliance & defect repair
Branch `submission/aptech-compliance-final`. Build 0/0; **42/42 tests**.

| Area | Change | Evidence |
|---|---|---|
| A. Homepage search | Text fields optional; ID-first resolution (homepage dropdowns) + text ambiguity | `FlightSearchViewModel`, `FlightController.Results`, `HomepageSearch_*` |
| B. Connecting form binding | `[Bind(Prefix="Request")]`; ordered `LegFlightIds` preserved; every leg re-validated | `BookingController.PassengerDetails`, `ConnectingBooking_*` |
| C. Round-trip reschedule | `RescheduleAsync` moves both legs atomically (inventory + fare delta + new ref); connecting rejected | `ReservationService.RescheduleAsync`, `RoundTrip_Reschedule_*`, `Connecting_Reschedule_IsRejected` |
| D. Financial reports | Revenue from completed payment ledger (charges − refunds) | `ReportsController`, `AdminReportsController.Revenue`, `Revenue_FromLedger_*` |
| E. Demo seeding | Safe horizon refresh (in-memory or `Seed:DemoFlights=true`), never overwrites booked flights | `DbInitializer.EnsureDemoFlightsInHorizonAsync` |
| F. Admin provisioning | Demo user removed from HasData; secure env-based production admin | `Phase18SecureAdminProvisioning`, `DbInitializer.ProvisionAdminsAsync` |
| G. Payment provider | Arbitrary provider fails Production; sandbox never in Production | `ServiceCollectionExtensions` |
| H. API parity | DTO return/connecting; API search via authoritative service; guest blocked | `ApiDtos`, `ApiBookingControllers`, `FlightSearchController` |
| P2. Logout | POST + antiforgery | `_Layout.cshtml` |

**Not executed (honest):** SQL Server fresh-DB migration, CI/PR, real SMTP, browser/device E2E, MVC WebApplicationFactory integration. Extended cabins (First/Club/smoking) remain a gap. See SUBMISSION/18-Known-Limitations.md.


## Final Aptech Submission Status (2026-12-10)

**Target:** stable, demonstrable academic submission/demo (not production-ready). No missing requirements invented.

| Req | Final status | Evidence (code/tests) | Notes |
|---|---|---|---|
| FR-01 Guest vs registered | PASS (demo) | AccountController/BookingController enforce auth; guest can search but cannot block/buy; E2E booking journeys pass | Server-side enforcement in MVC flow. |
| FR-02 Registration fields + SkyMiles=0 | PASS (demo) | RegisterViewModel/AccountController collect required fields; payment masked; SkyMiles initialized 0; Phase17 compliance tests | Password hashed; no raw card stored. |
| FR-03 Registered user can act as guest (search) | PASS (demo) | Search pages accessible; booking requires login | Search-only behavior supported. |
| FR-04 Origin/destination + ambiguity | PASS (demo) | FlightSearchService/FlightController + duplicate-city handling; Phase17/18 tests | Text + dropdown resolution. |
| FR-05 Nearest serviced city + distance | PASS (demo) | FlightSearchService serviced/nearest-city logic; destinations show nearest gateway + km; tests | Distance shown where configured. |
| FR-06 Direct/connecting + stopovers | PASS (demo) | FlightSearchService builds itineraries; stopover city name shown; connecting booking persisted | Multi-leg itinerary supported. |
| FR-07 Cabin class full combinations | **PARTIAL / BLOCKED** | Economy/Business implemented via DB seat classes | Full matrix (First/Club/smoking/non-smoking combinations) not implemented; **official Aptech brief unavailable**. |
| FR-08 One-way/round trip + date rules | PASS (demo) | Search/booking support one-way & round trip; past/future-date validation; E2E flows | Calendar/date inputs validated server-side. |
| FR-09 Return >= onward validation | PASS (demo) | Controller/service validation | Server-side enforced. |
| FR-10 Query/list flight details | PASS (demo) | Results/details show flight no, dep/arr, duration, seats/status | Implemented in search/details views. |
| FR-11 Date-range search; round trip = two tables + checkbox per flight | **PARTIAL / BLOCKED** | Round-trip search/selection exists; results show onward/return sections | Exact "two tables + checkbox per flight" UI per official brief not verified/implemented; **official Aptech brief unavailable**. |
| FR-12 Price sum + cancellation/refund policy | PASS (demo) | FareCalculator/ReservationService price totals; cancellation policy table/rules applied; tests | Server-side pricing/refunds. |
| FR-13 Block/reserve/confirm flow | PASS (demo) | ReservationService + booking controllers/views; E2E booking journeys | Hold/buy/confirm implemented. |
| FR-14 Two-week blocking policy | PASS (demo) | Service/validation enforces hold rules; background expiry worker | Policy enforced server-side. |
| FR-15 Blocking expiry/seat release/confirm before expiry | PASS (demo) | ReservationBackgroundService atomic claim/transactional release; tests | Idempotent expiry handling. |

**Fresh verification evidence (2026-12-10):** dotnet build AirlineReservation.sln -c Debug --nologo = 0 warnings/0 errors; dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj -c Debug --no-build --nologo = 206 passed, 7 skipped, 0 failed; dotnet test AirlineReservation.E2E/AirlineReservation.E2E.csproj -c Debug --no-build --nologo = 41 passed, 0 failed (Chromium). SQL Server integration tests remain skipped (not passed) without a configured SQL Server.
