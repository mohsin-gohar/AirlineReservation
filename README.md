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

### Demo login (Development)
- Admin: `demo@example.com` / `ChangeMe123!`

## Configuration
| File | Setting | Purpose |
|---|---|---|
| `appsettings.json` | `ConnectionStrings:DefaultConnection` | SQL Server connection |
| `appsettings.Development.json` | `Database:Provider` | `InMemory` (default demo) or `SqlServer` |
| `appsettings*.json` | `Notifications:Provider` | `smtp` (+ `Notifications:Smtp:*`) for real email, otherwise a clearly-marked preview/log adapter |
| `appsettings*.json` | `Payment:Provider` | must be a real provider in Production (sandbox is rejected) |

## Database
- Development (in-memory) needs no setup; `DbInitializer` seeds/detects and refreshes demo flight dates.
- SQL Server: set `Database:Provider` to `SqlServer` and run migrations (applied automatically at startup, or `dotnet ef database update`).
- See `SUBMISSION/19-Database-Setup-and-Migration-Guide.md`.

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
dotnet test AirlineReservation.sln --nologo
```
79 automated tests cover booking, cancellation/refund (including round-trip partial/zero policies), SkyMiles 
proportionality, connecting multi-leg booking (reserve/cancel/min-connection), atomic round-trip rescheduling (including 
ItineraryLeg synchronization), ledger-based revenue, search date boundaries, stopover names, serviced-city detection, 
duplicate city names, overnight/midnight-crossing arrivals, homepage ID search, payment masking, registration, 
security headers, round-trip route/same-flight validation, itinerary-aware admin overrides and the session-based admin 
reports gate, durable lifecycle operation identity (cancel/reinstate cycles), partial-refund SkyMiles consistency, 
admin reinstatement validation and payment idempotency operation-detail comparison.

## Documentation
Full academic package is in `SUBMISSION/` (certificate template, requirement spec, E-R diagram, algorithms, GUI/interface docs, test checklist, manuals, installation and DB guides, screenshots index). Requirement coverage is tracked in `AUDIT/APTECH_REQUIREMENTS_MATRIX.md`.

## Notes & limitations
See `SUBMISSION/13-Final-Checklist.md` for the honest, executed-vs-unverified status (SQL Server, CI, real SMTP and browser E2E are environment-dependent and not claimed as passed).