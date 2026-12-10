# Airline Reservation System (SkyPulse)

A web-based airline reservation system built with **.NET 8 / ASP.NET Core MVC / Razor / Entity Framework Core / SQL Server**. It supports flight availability search (direct and connecting), cabin selection, one-way and round-trip booking, fare holds (block) and purchase, whole-journey cancellation/refund, rescheduling, SkyMiles, notifications and an admin area.

## Requirements
- [.NET SDK 8.0](https://dotnet.microsoft.com/download) (verified with 8.0.428)
- SQL Server (LocalDB / Express / Developer) **or** the in-memory provider for a zero-setup demo
- A modern browser

## Quick start (Windows)

```powershell
# 1. Open a terminal in the folder that contains AirlineReservation.sln
dotnet restore AirlineReservation.sln
dotnet build AirlineReservation.sln --no-restore --nologo

# 2. (optional) run the automated tests
dotnet test AirlineReservation.sln --nologo

# 3. run the app
dotnet run --project AirlineReservation
```

Then open the URL printed in the console (default `http://localhost:5085`).

### Demo login (Development only)
- Admin: `demo@example.com` / `ChangeMe123!`
- This demo credential is shown/provisioned only when `ASPNETCORE_ENVIRONMENT=Development`. Production provisioning uses `Admin:Email` / `Admin:Password` configuration (no demo credentials).

## Configuration
| File | Setting | Purpose |
|---|---|---|
| `appsettings.json` | `ConnectionStrings:DefaultConnection` | SQL Server connection |
| `appsettings.Development.json` | `Database:Provider` | `InMemory` (default demo) or `SqlServer` |
| `appsettings*.json` | `Notifications:Provider` | `smtp` (+ `Notifications:Smtp:*`) for real email, otherwise a clearly-marked preview/log adapter |
| `appsettings*.json` | `Payment:Provider` | must be a real provider in Production (sandbox is rejected) |
| `appsettings*.json` | `ConnectionStrings:Redis` | shared session/cache; required in Production, optional in Development |
| `appsettings*.json` | `DataProtection:KeysPath` | shared key-ring directory; required in Production for multi-instance session cookies |
| `appsettings.Production.sample.json` | â€” | non-secret template of every Production key (copy, never commit real values) |

## Database
- Development (in-memory) needs no setup; `DbInitializer` seeds/detects and refreshes demo flight dates.
- SQL Server: set `Database:Provider` to `SqlServer` and run migrations (applied automatically at startup, or `dotnet ef database update`).
- See `SUBMISSION/19-Database-Setup-and-Migration-Guide.md`.

## Multi-instance / containers
- Production requires `ConnectionStrings:Redis` and a shared `DataProtection:KeysPath`; startup fails closed without them instead of running with single-instance in-memory sessions.
- `docker-compose.yml` + `Dockerfile` provide SQL Server, Redis and the app for local/CI use:

```powershell
Copy-Item .env.example .env   # edit secrets first
docker compose up -d mssql redis   # dependencies for SQL Server integration tests (localhost:14333)
docker compose up -d --build       # full stack at http://localhost:8080
```

- Load baseline: `powershell -File scripts/loadtest.ps1 -BaseUrl http://127.0.0.1:5080 -Concurrency 8 -DurationSeconds 15`
- Details and honest executed-vs-unverified status: `docs/operations/PRODUCTION_OPERATIONS.md` and `docs/audit/PHASE34_INFRASTRUCTURE_COMPLETION_REPORT.md`.

## Project layout
```
Controllers/        MVC controllers (Home, Flight, Booking, Account, Profile, ApiControllers)
Areas/Admin/        Admin area (Dashboard, Flights, Bookings, Users, Reports, CancellationPolicy)
Services/           ReservationService, FlightSearchService, FareCalculator, background workers, notifications
Models/             Entities, ViewModels, Itineraries
Data/               ApplicationDbContext (Fluent config + HasData seed)
Migrations/         EF Core migrations
Views/              Razor views (Home, Flight, Booking, Account, Admin, Shared)
wwwroot/            Static assets (css/js/images)
AirlineReservation.Tests/  xUnit test project
SUBMISSION/         Academic documentation (20 documents)
AUDIT/              Phase reports, requirement matrix, evidence
```

## Testing
```powershell
# Unit + integration (7 SQL Server tests skip when no server is configured)
dotnet test AirlineReservation.Tests --nologo

# End-to-end browser suite (Playwright; defaults to Chromium)
dotnet test AirlineReservation.E2E --nologo

# One browser engine
$env:E2E_BROWSER='firefox'; dotnet test AirlineReservation.E2E --nologo

# Responsive visual smoke (27 pages x 7 viewports)
dotnet test AirlineReservation.E2E --filter "FullyQualifiedName~VisualSmokeTests" --nologo
```

Latest executed results: **206 unit/integration passed, 7 skipped** (SQL Server unavailable here), and
**41/41 Chromium E2E passed** (34 journeys + 7 viewport tests, including axe-core WCAG A/AA scans with
0 critical/serious violations). Firefox and WebKit passed 34/34 on the last cross-browser run before
the final CSS-only change. See `docs/audit/PHASE34_INFRASTRUCTURE_COMPLETION_REPORT.md` for the
executed-vs-unverified breakdown.

## Documentation
Full academic package is in `SUBMISSION/` (certificate template, requirement spec, E-R diagram, algorithms, GUI/interface docs, test checklist, manuals, installation and DB guides, screenshots index). Requirement coverage is tracked in `AUDIT/APTECH_REQUIREMENTS_MATRIX.md`.

## Known limitations (Aptech submission)
- **Submission target:** stable, demonstrable academic submission/demo (not claimed production-ready).
- **SQL Server integration tests:** 7 tests are intentionally **skipped** (not passed) when no SQL Server is configured (`SQLSERVER_TEST_CONNECTION` / `ConnectionStrings:SqlServerTest`). Run them only when a real SQL Server instance is available.
- **FR-07 / FR-11:** remain **PARTIAL/BLOCKED** until the official Aptech requirements brief is available; no missing requirements were invented.
- **Real providers/infra not verified here:** real SMTP delivery, real payment provider, live multi-instance Redis, backups/restore, monitoring/alerting, HTTPS/HSTS deployment, production-scale load, penetration test, screen-reader/full keyboard audit.
- **Evidence:** see `FINAL_APTECH_SUBMISSION_REPORT.md`, `docs/audit/FINAL_INDEPENDENT_AUDIT.md`, and `docs/audit/PHASE34_INFRASTRUCTURE_COMPLETION_REPORT.md`.
