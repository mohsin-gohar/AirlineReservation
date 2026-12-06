# Phase 14 - SQL Server, Payment Recovery and Playwright E2E Report

**Date:** 2026-12-06
**Framework:** .NET 8 (ASP.NET Core MVC, Razor, EF Core 8, SQL Server in production)
**No push, merge or deployment was performed. `main` was not modified.**

## 1. Starting branch and SHA
- `fix/remaining-production-completion` @ `c16c621957d769b7415599f3fb9105c00828f034` (clean working tree)
- Verified parent commits: implementation `42a7000bd4c65f6a449e2f3530e69f88a2e867e0`, baseline `178757906b97c3e4c8c235a34bca821f4e5775e9`
- `main` = `dc3a22d2c1ee3e49a92493f35f93bc1bb3f308fe` (untouched)
- Independent baseline: restore OK, build **0/0**, tests **160 passed / 0 failed / 0 skipped**

## 2. Final branch and SHA
- Branch: `fix/remaining-production-completion`
- Code/test commit: `96c5a69e3756bca9f72323445d88eae6a95ab247`
- This documentation commit follows on the same branch; the branch head at hand-off is reported in the chat message. Nothing was pushed.

## 3. Phase 13 claims independently verified
| Claim | Evidence | Verdict |
|---|---|---|
| Every `ReservationService` payment path uses `PaymentOrchestrator` | 7 orchestrated call sites (create, connecting, confirm, reschedule single/round-trip, cancel, reinstatement); no direct gateway call in `ReservationService` | **PASS** |
| PaymentOperation committed before provider call | Code in `PaymentOrchestrator.ExecuteAsync`; test observes `Pending` inside the gateway callback | **PASS** |
| External payment calls outside DB transactions | Orchestrator opens the transaction only after the provider result. **BUT** `/api/payments/charge` and `/refund` called the gateway inside an open transaction | **FAIL - fixed in Phase 14** |
| Timeout / post-provider-success failures recoverable | `RequiresReconciliation` status + preserved provider id; retry does not re-charge; reconciliation test | **PASS** |
| Reconciliation sufficiently strict | Matches key + booking + amount + type + completed; zero/multiple matches never auto-resolved | **PASS** |
| Hold expiry atomic on SQL Server | Code uses one relational transaction around claim + release, but the SQL test is skipped here | **NOT VERIFIED (SQL skipped)** |
| Concurrent workers cannot release one hold twice | InMemory two-context test passes; SQL Server test compiled but skipped | **NOT VERIFIED on SQL Server** |
| SMTP validation uses exact sender of `MailMessage` | `SmtpSettings.ResolveSender` used by both; DI tests pass | **PASS** |
| Rate-limit policies attached to endpoints | `[EnableRateLimiting]` metadata tests; `UseRateLimiter` after `UseRouting` | **PASS (metadata; live 429 not exercised)** |
| Admin DTOs prevent overposting | `FlightAdminRequest`, `CancellationRuleRequest`; update allow-list; tests | **PASS** |
| Seat inventory cannot be inflated | Capacity guard (availability + active booked/held seats per cabin); tests | **PASS** |
| Health/readiness check dependencies | `/health/ready` checks DB connectivity + pending migrations; HTTP 200 verified; failure path not exercised | **PASS (partial)** |
| Demo seeding safe/repeatable | Opt-in, idempotent, booked flights untouched; 4 tests | **PASS** |
| Tests weakened/removed | Diff shows only constructor updates plus new tests; baseline 160 still pass | **PASS (none removed)** |

Additional Phase 14 defects found and fixed:
- `PassengerDetails` bound prefix `Request.*` while the tuple view posts `Item1.*` -> every UI booking POST returned 404. Fixed (accepts both prefixes).
- MVC flight search did not reject identical origin/destination (API did). Fixed.
- Login page overflowed 16 px at 768 px viewport. Fixed.
- Footer heading order; payment endpoints transaction misuse (above).

## 4. Files actually reviewed
`Services/PaymentOrchestrator.cs`, `ReservationService.cs`, `ReservationBackgroundService.cs`, `SmtpSettings.cs`, `SmtpNotificationDelivery.cs`, `PaymentReconciliationService.cs`, `IPaymentGateway.cs`, `SandboxPaymentGateway.cs`, `Controllers/ApiBookingControllers.cs`, `ApiControllers.cs`, `BookingController.cs`, `FlightController.cs`, `Areas/Admin/Controllers/ApiAdminControllers.cs`, `FlightsController.cs`, `DTOs/ApiDtos.cs`, `Models/PaymentOperation.cs`, `Program.cs`, `Extensions/ServiceCollectionExtensions.cs`, migrations/snapshot, `wwwroot/css/account.css`, `wwwroot/css/aviation.css`, `Views/Shared/_Layout.cshtml`, existing test suites, CI workflow.

## 5. Files modified and created
Modified: `Controllers/ApiBookingControllers.cs`, `Controllers/BookingController.cs`, `Controllers/FlightController.cs`, `Services/PaymentOrchestrator.cs`, `AirlineReservation.csproj`, `AirlineReservation.sln`, tests (`Phase22RemediationTests`, `Phase22ReviewTests`, `Phase23ReinstatementValidationTests`, `Phase28PaymentOrchestrationTests`, `TestServices`), `.github/workflows/ci.yml`.
Created: `AirlineReservation.Tests/SqlServerIntegrationTests.cs`, `AirlineReservation.E2E/*` (`E2EFixture`, `PublicJourneyTests`, `BookingJourneyTests`, `AdminJourneyTests`, `ResponsiveTests`), `docs/operations/SQL_SERVER_INTEGRATION_SETUP.md`, this report, `PHASE14_FILE_AUDIT_LEDGER.md`.

## 6. SQL Server integration tests executed
**0 executed.** 7 relational tests are compiled and reported as **Skipped**: migrations on a fresh database, unique constraints, FK + decimal precision, RowVersion conflicts, concurrent last-seat booking, two-worker hold expiry, payment-orchestrator post-provider DB failure with reconciliation evidence.
Reason: no SQL Server, LocalDB or Docker on this machine (`sqlcmd` client only). Exact setup and commands: `docs/operations/SQL_SERVER_INTEGRATION_SETUP.md`. They are not claimed as passed.

## 7. Payment recovery scenarios executed (InMemory, real orchestration code)
All of the following pass in `Phase28PaymentOrchestrationTests` / existing lifecycle tests: successful charge; declined charge; provider exception; timeout; unknown result; provider success + local DB failure; failed refund; successful/partial refund; duplicate charge; duplicate refund; duplicate cancellation; duplicate reinstatement (including concurrent); key reuse with different amount/booking/type; reconciliation with exactly one, zero and multiple matches; retry of failed and unknown operations. The critical sequence (persist -> provider success -> DB failure -> retry -> no re-charge -> `RequiresReconciliation` -> reconcile after matching evidence) is covered by `CriticalRecovery_ProviderSuccessThenDbFailure_NoRechargeAndSafeReconciliation` and by the SQL Server test (skipped).

## 8. Playwright tests executed
**28/28 passed (Chromium).** Real app launched on a free port (Development, EF InMemory, sandbox payments, logging notifications), real Chromium via `Microsoft.Playwright` 1.65.2.
Journeys: home; privacy/contact/about; registration -> logout -> login -> logout; identical origin/destination validation; direct-flight results; invalid booking status lookup; complete booking purchase with confirmation reference verified through `/Booking/Status?reference=` and MyBookings; invalid passenger form; draft/emergency-contact/idempotency continuity; anonymous admin blocked; admin dashboard + flights/bookings/users/cancellation policy/reports pages; invalid admin flight form; responsive overflow at 8 widths for home and 5 widths for login; mobile nav toggle + Escape.
Failure screenshots and traces are retained in `docs/audit/evidence/phase14/` (they were captured before the fixes below).

## 9. Browser and viewport coverage
- Browsers: **Chromium only** (Firefox/WebKit were not installed; not claimed).
- Viewports: 1440, 1280, 1024, 768 (home) plus 430, 390, 375, 360 for home; 1440, 1024, 768, 390, 360 for login.

## 10. Exact build output
`dotnet build AirlineReservation.sln --nologo` -> **Build succeeded. 0 Warning(s), 0 Error(s)** (`TreatWarningsAsErrors=true`).

## 11. Exact test totals
- `AirlineReservation.Tests`: **Passed 164, Failed 0, Skipped 7, Total 171**
- `AirlineReservation.E2E`: **Passed 28, Failed 0, Skipped 0, Total 28**
- Combined: **192 passed, 7 skipped, 0 failed (199 total)**

## 12. CI result
The workflow now has separate unit, SQL Server (SQL Server 2022 service, secret-based password), E2E (Playwright Chromium) and publish jobs, with artifacts. **No GitHub Actions run was executed from this machine** (nothing was pushed), so there is no run URL. The SQL job requires the `SQLSERVER_SA_PASSWORD` secret.

## 13. Failed tests and their fixes
First E2E run: 6 failures.
- Booking POST 404: `PassengerDetails` prefix mismatch (`Request` vs `Item1`) -> fixed in `BookingController`.
- Search validation missing: MVC lacked origin==destination check -> added.
- Login 768 px overflow (16 px) -> auth media query width corrected.
- Registration test clicked a footer submit button / used a link for a POST-only logout -> selectors corrected to the real main form and logout form.
Second run: 4 failures (booking still 404 because the first fix came after; registration selector) -> fixed.
Final: **28/28**.
Payment API transaction defect was found by code review and fixed by routing both endpoints through `PaymentOrchestrator`; tests updated accordingly.

## 14. Remaining defects
- No known defect in the tested Chromium journeys.
- Not covered by E2E: declined/timeout/unknown payments, cancellation/refund/reinstatement/reschedule in the browser, connecting-flight booking, duplicate submission, successful flight create/edit, cancellation-policy CRUD, admin concurrency conflicts. These are covered by unit tests where applicable and listed as gaps.
- Cross-browser behavior (Firefox/WebKit) unverified.
- SQL Server relational guarantees unverified here.
- No axe automated scan.

## 15. Infrastructure limitations
No SQL Server/LocalDB/Docker; no Firefox/WebKit browsers; no axe runner; no load-testing tooling; external font/image hosts are blocked in the sandbox (fonts fall back, no functional impact).

## 16. Remaining external dependencies
Original APTECH brief (FR07/FR11), real payment provider, real SMTP account, production SQL Server, shared session/cache store, backup storage/restore verification, monitoring, HTTPS/domain/deployment. See `docs/operations/PRODUCTION_OPERATIONS.md`.

## 17. Completion assessment
- **Academic/demo:** strong. Build clean, 192 tests passing (7 SQL tests pending infrastructure), full Chromium booking and admin smoke journeys, payment orchestration with durable recovery evidence.
- **Production readiness: NOT production-ready.** Real providers, SQL Server verification, shared session store, monitoring/backups and cross-browser/a11y evidence remain outstanding.
