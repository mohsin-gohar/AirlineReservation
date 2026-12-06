# File-Level Audit Ledger

Branch `fix/remaining-production-completion`, based on `phase27-final-completion` @ `1787579`.
Status: **R** = reviewed, **M** = modified, **A** = added. Evidence = tests/commands.

| File | Purpose | Status | Findings | Fix applied | Tests / evidence |
|---|---|---|---|---|---|
| `Services/PaymentOrchestrator.cs` | Central charge/refund orchestration | A | Payment calls were scattered across `ReservationService` with no durable operation | Durable `PaymentOperation` before provider call; no DB transaction around provider; idempotency conflict detection; unknown → `RequiresReconciliation`; local commit after result | `Phase28PaymentOrchestrationTests` (17) |
| `Services/ReservationService.cs` | Booking/confirm/reschedule/cancel/reinstate | M | 9 direct `IPaymentGateway` calls; no durable operation | All flows routed through `PaymentOrchestrator`; gateway dependency removed | 160/160 tests |
| `Services/ReservationBackgroundService.cs` | Hold expiry + notifications | M | Claim committed before seat release → crash window | Claim + inventory release in one relational transaction; per-booking reference; structured logs | `Phase26BackgroundWorkerTests` (+5) |
| `Services/SmtpSettings.cs` | SMTP configuration source | A | Validation used `Sender`, delivery used `From` | One `ResolveSender`; strict production validation; credential completeness | `Phase26NotificationConfigTests` |
| `Services/SmtpNotificationDelivery.cs` | SMTP transport | M | Sender mismatch | Uses `SmtpSettings.ResolveSender` | same |
| `Extensions/ServiceCollectionExtensions.cs` | DI/composition | M | Inline SMTP validation duplicate; rate limiter registration | Calls `SmtpSettings.ValidateForProduction`; registers `PaymentOrchestrator` | build + DI tests |
| `Program.cs` | Startup pipeline | M | `UseRateLimiter` before routing; no health endpoints | Limiter after routing; `/health/live`, `/health/ready` (DB + pending migrations, 503 on failure) | HTTP run; `Phase28RateLimitAndHealthTests` |
| `Controllers/ApiControllers.cs` | Public/API controllers | M | API search validation weaker than MVC; some endpoints unthrottled | Horizon/origin≠destination/passenger/seat-class validation; limiter on public lookups and auth | `Phase28SearchAndInventoryValidationTests` |
| `Areas/Admin/Controllers/ApiAdminControllers.cs` | Admin API | M | Cancellation policy bound entity; seats could be inflated | DTO + cross-field validation + duplicate check; capacity guard + concurrency conflict | `Phase28AdminApiValidationTests` |
| `Areas/Admin/Controllers/FlightsController.cs` | Admin flight forms | M | Entity binding/`db.Update` overposting | `[Bind]` allow-list on create; explicit property copy on edit | build + review |
| `DTOs/ApiDtos.cs` | API contracts | M | No cancellation rule DTO | `CancellationRuleRequest` with data annotations | unit test via `Validator` |
| `Views/Shared/_Layout.cshtml` | Shared layout | M | Footer `h5` after `h1` → heading-order | Footer labels are `<p class="footer-heading">` | Lighthouse heading-order |
| `wwwroot/css/aviation.css` | Design system override | M | Footer heading style only targeted `h6`; skeleton overlay unstyled | `.footer-heading` style; `#skeletonOverlay` hidden/fixed | browser computed styles |
| `.github/workflows/ci.yml` | CI | M | Only restore/build/test | Added vulnerability scan, TRX artifact, build artifact; documented unconfigured SQL/E2E/axe stages | workflow file (no run URL) |
| `AirlineReservation.Tests/TestServices.cs` | Test composition | A | ReservationService constructor changed | Wires real `PaymentOrchestrator` with the same gateway | all tests |
| `AirlineReservation.Tests/Phase28*.cs` | New tests | A | Missing coverage | Payment orchestration, admin validation, rate-limit/health, search parity/inventory, demo seeding | 59 new tests |
| Existing `ReservationServiceTests`, `Phase17/18/20/21/22/23/25/26` tests | Regression suite | M | Constructor updated only | `TestServices.Reservation(db)` | 101 existing tests still pass |

Not modified: `main`, existing migrations, `SUBMISSION/` evidence, production configuration.
