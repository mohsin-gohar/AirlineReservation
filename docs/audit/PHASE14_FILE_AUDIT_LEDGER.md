# Phase 14 - File Audit Ledger

Branch `fix/remaining-production-completion`, starting at `c16c621`.
Status: **R** reviewed, **M** modified, **A** added, **NV** not verifiable in this environment.

| File | Purpose | Status | Findings | Fix / evidence |
|---|---|---|---|---|
| `Services/PaymentOrchestrator.cs` | Durable charge/refund orchestration | M | Post-provider commit failure always became reconciliation, even when a concurrent request had already recorded the matching ledger row | Exact-match ledger check -> `Reconciled`/`AlreadyCompleted`; unit tests |
| `Controllers/ApiBookingControllers.cs` | Payment API endpoints | M | Provider called while a DB transaction was open; rollback discarded the PaymentOperation history | Both endpoints now use `PaymentOrchestrator`; pre-checks (ownership, positive amount, outstanding/refund cap, idempotency) preserved; existing tests updated |
| `Controllers/BookingController.cs` | Booking workflow | M | `PassengerDetails` bound `Request.*` but the tuple view posts `Item1.*` -> 404 on every UI booking | Accepts `Item1` (primary) and `Request` (legacy); E2E complete purchase passes |
| `Controllers/FlightController.cs` | Search/results | M | MVC accepted identical origin and destination (API rejected) | Validation added; E2E search-validation test |
| `wwwroot/css/account.css` | Auth layout | M | 16 px horizontal overflow at 768 px | Width corrected in the <=900 px media query; Playwright viewport tests |
| `Views/Shared/_Layout.cshtml` | Shared layout | M | Footer heading-order | Footer labels are non-heading text; Lighthouse heading-order no longer reported |
| `wwwroot/css/aviation.css` | Design system | M | Footer heading style targeted only `h6` | `.footer-heading` style added |
| `AirlineReservation.csproj` | Project file | M | Main project compiled the nested E2E project | `<Compile Remove="AirlineReservation.E2E/**/*.cs" />` |
| `AirlineReservation.sln` | Solution | M | E2E project not included | E2E project added |
| `.github/workflows/ci.yml` | CI | M | Single build/test job | Unit, SQL Server service job, Playwright E2E and publish jobs with artifacts; unavailable stages documented |
| `AirlineReservation.Tests/SqlServerIntegrationTests.cs` | Relational tests | A | No SQL Server tests existed | 7 tests gated by `SQLSERVER_TEST_CONNECTION`, isolated `SkyPulseTest_<guid>` database, real migrations |
| `AirlineReservation.Tests/Phase28PaymentOrchestrationTests.cs` | Payment tests | M | Missing scenarios | +4 tests (provider exception, retry after decline, duplicate refund, full recovery sequence) |
| `AirlineReservation.Tests/TestServices.cs` | Test composition | M | PaymentController constructor changed | `Orchestrator()` helper |
| `AirlineReservation.Tests/Phase22RemediationTests.cs`, `Phase22ReviewTests.cs`, `Phase23ReinstatementValidationTests.cs` | Existing tests | M | Constructor only | Updated to real orchestrator; no assertions removed |
| `AirlineReservation.E2E/E2EFixture.cs` | E2E infrastructure | A | No browser E2E existed | App process + Chromium, tracing, failure screenshots, console/network capture |
| `AirlineReservation.E2E/PublicJourneyTests.cs` | Public journeys | A | - | 8 browser journeys |
| `AirlineReservation.E2E/BookingJourneyTests.cs` | Booking journeys | A | - | Purchase + persisted reference, invalid passenger, draft continuity |
| `AirlineReservation.E2E/AdminJourneyTests.cs` | Admin journeys | A | - | Unauthorized block, dashboard/pages, invalid flight form |
| `AirlineReservation.E2E/ResponsiveTests.cs` | Responsive journeys | A | - | 8 home widths, 5 login widths, mobile nav keyboard |
| `docs/operations/SQL_SERVER_INTEGRATION_SETUP.md` | Setup instructions | A | SQL Server unavailable | Docker connection + commands; tests marked skipped |
| `docs/audit/PHASE14_SQL_PAYMENT_E2E_REPORT.md` | Phase report | A | - | Evidence and honest gaps |
| `docs/audit/evidence/phase14/*` | Failure screenshots/traces | A | Captured before the fixes | Retained as evidence of the defects that were fixed |

Not modified: `main`, existing migrations, `SUBMISSION/` evidence, production configuration.
