# Phase 25 — Repository Inventory

**Branch:** `phase25-complete-project`
**Base (verified):** `f77ee9c756e29ffc01eb4280d4b1839edcd6daab`
**Date:** 2026-12-05

## Method
- `git ls-files` inventory; every first-party source file classified.
- Vendor files (`wwwroot/lib/**`), compiled artifacts (`bin/`, `obj/`) and binaries excluded from manual logic review.
- Marker scan for `TODO`, `FIXME`, `HACK`, `NotImplementedException` → **0 found**.

## First-party application files (all inspected)

| Area | Files | Inspected | Functional | Notes |
|------|-------|-----------|------------|-------|
| Root config | `Program.cs`, `appsettings*.json`, `AirlineReservation.csproj` | Yes | Yes | Fixed DI registration for reconciler |
| Controllers | `Account`, `Booking`, `Flight`, `Home`, `Newsletter`, `Profile` | Yes | Yes | TicketOptions aligned to service |
| API controllers | `ApiControllers`, `ApiBookingControllers` | Yes | Yes | Payment state machine + idempotency detail compare |
| Admin controllers | `Areas/Admin/Controllers/*` (8) | Yes | Yes | Entity leakage removed; payment-ops visibility added |
| Authorization | `AdminAuthorizeAttribute`, policies in `ServiceCollectionExtensions` | Yes | Yes | Admin/Clerk/RegisteredUser/Guest/BookingAccess |
| Services | `ReservationService`, `FlightSearchService`, `FareCalculator`, `PaymentReconciliationService`, `SandboxPaymentGateway`, `SmtpNotificationDelivery`, `LoggingNotificationDelivery`, `ReservationBackgroundService`, `DbInitializer`, `PaymentMask` | Yes | Yes | Reconciler now DI-registered |
| Domain models | `Entities`, `Itineraries`, `LifecycleOperation`, `PaymentOperation`, `ViewModels` | Yes | Yes | New durable operation records |
| DTOs | `ApiDtos` | Yes | Yes | Added safe response projections |
| Data | `ApplicationDbContext`, `ApplicationDbContextDesignTimeFactory` | Yes | Yes | New indexes; snapshot clean |
| Migrations | 20 files incl. `Phase23LifecycleOperations`, `Phase24PaymentOperations` | Yes | Yes (not run on SQL Server) | Model/snapshot consistent |
| Razor views | 40+ views incl. shared `_Layout` | Yes | Yes | No dead links found in E2E |
| JavaScript | `site.js` | Yes | Yes | Trip-field gating intact |
| CSS | `base`, `navbar`, `home`, `motion`, `admin` (ANSI), etc. | Yes | Yes | **Fixed**: motion.css hid desktop nav |
| Tests | 10 xUnit files | Yes | Yes | 86 passing |
| CI | `.github/workflows/ci.yml` | Yes | Yes | push/PR triggers, warnings-as-errors |
| Docs | `README`, `AUDIT/*`, `SUBMISSION/*` | Yes | Yes | Historical reports labeled |
| ZIP | `AirlineReservation-SOURCE.zip` | Yes | Yes | Regenerated, verified |

## Defects found & fixed this phase
1. `motion.css` duplicated `.site-nav`/`.nav-menu` after `navbar.css`, applying mobile styles at all widths → desktop nav invisible/unclickable and banner intercepted clicks. **Fixed** (duplicates removed).
2. Desktop nav overflowed at 1024px (171px horizontal scroll). **Fixed** (breakpoint 991→1099px).
3. Admin APIs returned raw EF entities/navigation graphs. **Fixed** (explicit DTO projections).
4. `PaymentReconciliationService` was unregistered/unused. **Fixed** (DI + admin-only endpoints).
5. `TicketOptions()` used `returnFlight.Departure > flight.Departure` and ignored the exact return date. **Fixed** (overnight-aware `flight.Arrival` + return-date match).