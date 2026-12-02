# PHASE 5 — TEST EVIDENCE

**Phase:** 5 of 16

---

## Automated Test Execution Evidence

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, after Phase 5 flight-search implementation) |
| `dotnet build AirlineReservation.Tests/AirlineReservation.Tests.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, test project added in Phase 5) |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | **Passed: 7, Failed: 0, Skipped: 0 (Total: 7)** ✅ (2026-12-01) |

### Phase 5 Test Results (FlightSearchServiceTests)

| Test | Result | Notes |
|---|---|---|
| FlightSearchService_FindsDirectFlightWithAvailableSeats | ✅ PASS | Direct itinerary, price = Σ per-traveler × travelers |
| FlightSearchService_ReturnsEmptyWhenNoFlightSchedulesOnDate | ✅ PASS | Empty result path |
| FlightSearchService_RequiresSufficientSeatInventory | ✅ PASS | Seat inventory respected |
| FlightSearchService_FindsValidConnectingRouteWithStopover | ✅ PASS | Multi-leg + stopover found (after BUG-007 fix) |
| FlightSearchService_RejectsInvalidConnectionBelowMinimumConnectionTime | ✅ PASS | BUG-008 fix verified |
| FlightSearchService_ReturnsConfiguredFareWithAdvancePurchaseDiscount | ✅ PASS | Dynamic pricing/discount verified |
| FlightSearchService_ResolvesNearestServicedCity | ✅ PASS | Nearest serviced resolution |

### Regression evidence
- Phase 0–4 regression gates re-verified in the Phase 5 build (DI, JWT, RBAC, migrations, model snapshot).
- No new EF Core migrations were required for Phase 5 (view models + in-memory route search only).

---

## PHASE 6 — TEST EVIDENCE

**Phase:** 6 of 16 — Booking, blocking and confirmation

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, after Phase 6 concurrency hardening) |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | **Passed: 7, Failed: 0, Skipped: 0 (Total: 7)** ✅ (2026-12-01) |
| `dotnet ef migrations add Phase6SeatConcurrency` | ✅ Migration + designer + snapshot generated successfully |

### Phase 6 regression notes
- Flight RowVersion concurrency token added; no existing test regressions.
- Conflict handling added to Create/Confirm/Cancel and reschedule paths without changing success-path signatures.
- No production database was touched; migration applied only to source control.

---

## PHASE 7 — TEST EVIDENCE

**Phase:** 7 of 16 — Payment, refund and financial integrity

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, after Phase 7 gateway/idempotency work) |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | **Passed: 11, Failed: 0, Skipped: 0 (Total: 11)** ✅ (2026-12-01) |
| `dotnet ef migrations add Phase7PaymentIdempotency` | ✅ Columns + unique filtered index migration generated |

### Phase 7 test results (PaymentGatewayTests)

| Test | Result | Notes |
|---|---|---|
| ChargeAsync_ReturnsSuccessWithGatewayReference | ✅ PASS | Gateway transaction id generated and persisted in result |
| ChargeAsync_ReusesOriginalResultForSameIdempotencyKey | ✅ PASS | Retry returns same transaction — no second charge |
| RefundAsync_IsIdempotentForSameKey | ✅ PASS | Refund retry returns same transaction |
| Gateway_RejectsNonPositiveAmounts | ✅ PASS | Invalid amount rejected with reason |

### Phase 7 regression notes
- Phase 5 (7 tests) and Phase 6 gates remain green alongside the 4 new payment tests.
- No production database was touched; migration is source-only.

---

## PHASE 8 — TEST EVIDENCE

**Phase:** 8 of 16 — Cancellation and rescheduling

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, after Phase 8 refund/reschedule work) |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | **Passed: 14, Failed: 0, Skipped: 0 (Total: 14)** ✅ (2026-12-01) |

### Phase 8 test results (ReservationServiceTests)

| Test | Result | Notes |
|---|---|---|
| CancelAsync_RejectsCancellationAfterDeparture | ✅ PASS | No refund after departure; booking stays active |
| CancelAsync_CapsRefundAtNetAmountCharged | ✅ PASS | 100% policy capped at 200 actually charged |
| CancelAsync_AccountsForPriorRefundsWhenBoundingRefund | ✅ PASS | Net-of-refund bound respected (500 charged, 450 refunded → 50) |

### Phase 8 regression notes
- Phases 5–7 gates (11 tests) remain green alongside the 3 new tests.
- No EF migration needed — no entity shape change in Phase 8.

---

## PHASE 9 — TEST EVIDENCE

**Phase:** 9 of 16 — Passenger profiles and SkyMiles

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, after Phase 9 profile/loyalty work) |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | **Passed: 15, Failed: 0, Skipped: 0 (Total: 15)** ✅ (2026-12-01) |

### Phase 9 test results (added to ReservationServiceTests)

| Test | Result | Notes |
|---|---|---|
| CancelAsync_ReversesMilesInProportionToRefund | ✅ PASS | 25% refund on 500 fare reverses 125 miles (balance 875) |

### Phase 9 regression notes
- Phases 5–8 gates (14 tests) remain green alongside the new loyalty test.
- No EF migration needed — existing User/SkyMilesTransaction columns reused.

---

## PHASE 10 — TEST EVIDENCE

**Phase:** 10 of 16 — Admin and reservation clerk system

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, after Phase 10 admin/clerk work) |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | **Passed: 15, Failed: 0, Skipped: 0 (Total: 15)** ✅ (2026-12-01) |

### Phase 10 regression notes
- Phases 5–9 gates (15 tests) remain green.
- Admin area compiles with updated role attributes and role-aware navigation.

### Manual verification still pending
- Clerk login → Flights/Bookings/Dashboard reachable; Users/Cancellation Policies blocked and hidden.
- Admin override Active ↔ Cancelled seat inventory transitions in the browser.

---

## PHASE 11 — TEST EVIDENCE

**Phase:** 11 of 16 — Notifications and background processing

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | **Build succeeded. 0 Warning(s). 0 Error(s).** ✅ (2026-12-01, after Phase 11 notification retry work) |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | **Passed: 15, Failed: 0, Skipped: 0 (Total: 15)** ✅ (2026-12-01) |
| `dotnet ef migrations add Phase11NotificationRetry` | ✅ Columns added to Notifications |

### Phase 11 regression notes
- Phases 5–10 gates (15 tests) remain green.
- No production database touched; migration source-only.


## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.

