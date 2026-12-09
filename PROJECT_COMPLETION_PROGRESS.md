# AirlineReservation — Project Completion Progress

> **Status note (2026-12-09):** the numbered phases below are historical per-phase snapshots.
> Current verified status lives in `docs/audit/FINAL_INDEPENDENT_AUDIT.md` and
> `docs/audit/PHASE34_INFRASTRUCTURE_COMPLETION_REPORT.md` (206 unit/integration tests passing,
> 7 SQL Server tests skipped; Chromium E2E 41/41; axe-core 0 critical/serious).

Branch: `admin-panel-improvements`
Started: 2026-12-08
Updated: 2026-12-08

## Phase 0 — Build Repair (COMPLETE)
- Quarantined corrupted previous-attempt artifacts outside the project (`_quarantine_phase0`).
- Restored `Areas/Admin/Controllers/AdminAuthorizeAttribute.cs` from HEAD.
- Repaired `Controllers/ApiControllers.cs` (null-byte corruption, duplicate `AuthController`, truncated ending).
- Added `User.PasswordResetKey/PasswordResetExpiry` + password DTOs; hardened reset-token check.
- EF migration `Phase29PasswordReset`.
- Build: 0 warnings / 0 errors. Full suite green at the time (170 passed, 7 skipped).

## Phase 1 — Core verification (COMPLETE)
- Build + full suite green. Verified existing: auth/JWT/cookie, guest access, flight search (direct/connecting/round-trip), booking creation, fare calc, sandbox payment, booking history, cancellation, check-in, rescheduling, SkyMiles, admin CRUD.

## Phase 3 — Seat selection (COMPLETE)
- `SeatAssignment` entity + unique `(FlightId, SeatNumber)` index; one seat per passenger.
- `SeatMapService`: deterministic cabin layout, DB-backed occupancy, per-passenger validation, auto-assignment, partial-selection, release on cancellation, reallocation on reschedule + reinstatement.
- Seats allocated on every leg: round-trip (onward + return), connecting (all legs), primary leg reschedule, round-trip + connecting reschedule.
- Pre-payment seat validation so taken/invalid seats never reach the payment provider.
- Interactive, accessible seat map + per-passenger selectors on the booking page; per-passenger seat display + cabin/promo on confirmation.
- Seat release on cancellation; cabin inventory always kept in sync with concrete assignments.
- Tests in `Phase30SeatAndPromoTests`.

## Phase 4 — Cancellation / refunds (COMPLETE, verified + extended)
- Existing policy refunds, partial refunds, SkyMiles reversal, idempotency preserved.
- Seats + inventory restored; per-passenger assignments removed; cancellation notification queued + SMTP template.
- Full test coverage preserved.

## Phase 5 — Check-in (COMPLETE, verified)
- Existing check-in preserved; per-passenger seats shown on ticket; full tests green.

## Phase 6 — Rescheduling (COMPLETE, extended)
- Single-leg + round-trip + **N-leg connecting rescheduling** (atomic, full re-validation, fare difference, inventory, seats, itinerary re-sync).
- Seat re-allocation on reschedule; `legFlightIds` accepted by MVC + API + service.
- Replaces prior "Connecting itineraries cannot be rescheduled" rejection test with positive atomic test.

## Phase 7 — Promo codes (COMPLETE + admin)
- `PromoCode` + `PromoRedemption`; percentage/fixed, validity window, min spend, global + per-user caps; discount server-authoritative.
- Applied on booking + review; discounted total shown; fully-discounted (zero-total) bookings bypass provider; connecting + round trip supported.
- `PromoCodeService`, `PromoValidation`, booking fields `PromoCode`/`DiscountAmount`.
- Admin `PromoCodesController` + views (create/edit/delete/list), normalization, uniqueness, validation; redemption history + `UseCount` preserved; sidebar link.
- EF migration `Phase30SeatsAndPromoCodes`.
- Tests: `Phase30SeatAndPromoTests`, `Phase32AdminPromoCodesTests`.

## Phase 8 — SkyMiles (COMPLETE, verified)
- Existing earning/redemption reversal + reinstatement preserved; tests green.

## Phase 9 — Notifications / email (COMPLETE code paths + local SMTP verification; external SMTP creds required for real inbox delivery)
- `INotificationDelivery.SendPasswordResetAsync` (non-breaking default) + `SmtpNotificationDelivery` SMTP implementation + `LoggingNotificationDelivery` preview.
- SMTP correct sender/recipient/subject + reset link `/Account/ResetPassword?token=…`; one-hour single-use token; no plaintext; enumeration-safe; rate limiting; anti-forgery; login link.
- **Local SMTP capture test** (`Phase33SmtpSendTests`) verifies actual emitted message against an in-process server (no external credentials).
- Booking confirmation, blocking reminder, schedule change, cancellation + refund emails queued; SMTP templates; background dispatcher retry/idempotency.
- Production `App:PublicBaseUrl` validation rejects localhost/missing base URL; `SmtpSettings.ValidateForProduction` checks host/port/sender/TLS/credentials.
- Only real inbox delivery needs real SMTP credentials/`Notifications:Provider=smtp`.

## Phase 10 — UI / responsive (COMPLETE; verified via Playwright E2E visual smoke tests)
- Seat map responsive styles; responsive admin promo forms; existing responsive layouts preserved.
- Resolved 360px grid overflow on `/Booking/Create` and `.skip-link` bounding-box offscreen alignment in `wwwroot/css/booking.css` and `wwwroot/css/base.css`.
- Fully verified with Playwright E2E suite across all 7 target viewports (360x800, 390x844, 768x1024, 1024x768, 1280x800, 1440x900, 1920x1080): 0 layout overflows, 0 broken local images, 0 JS console errors.

## Phase 11 — Security hardening (COMPLETE baseline)
- Server-authoritative pricing/discounts; no client trust; CSRF on all POSTs; rate limiting on auth + booking; anti-enumeration; single-use reset; no plaintext passwords; no secret logging; EF parameterized; concurrency via unique indexes + rowversion; admin gating (`[AdminAuthorize]`, `UserRole.Admin`).
- Promo redemption transactional with booking; redemption caps rechecked server-side.

## Phase 12 — Final QA (COMPLETE automated; all unit & E2E tests passing)
- Full unit/integration test suite: **201 passed, 7 skipped, 0 failed** (Total 208); skipped items are environment-dependent checks not available in this run.
- Full Playwright E2E test suite: **41 passed, 0 skipped, 0 failed** (Total 41).
- Build: **0 warnings / 0 errors** (`TreatWarningsAsErrors=true`).
- `dotnet ef migrations has-pending-model-changes`: none. All EF Core migrations up to date (`Phase30SeatsAndPromoCodes`).

## EF migrations added
- `Phase29PasswordReset`
- `Phase30SeatsAndPromoCodes`
