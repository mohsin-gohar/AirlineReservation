# SkyPulse Airlines — Reservation System

An ASP.NET Core MVC + REST API airline reservation platform: flight search, 14-day fare holds, ticket purchase, cancellation/refunds, online check-in, rescheduling, SkyMiles, an admin operations console, and a JWT-secured API.

## Stack

- **.NET 10** / ASP.NET Core MVC (Razor views) + Web API controllers
- **Entity Framework Core 10** — SQL Server in production, SQLite for local dev/tests
- **JWT Bearer** authentication for `/api/**`, session authentication for the MVC portal
- Vanilla CSS/JS front-end (Bootstrap 5 + jQuery validation already bundled)

## Quick start

### Option A — SQL Server (production default)

1. Install the .NET 10 SDK and SQL Server (LocalDB/Express is fine).
2. Update `ConnectionStrings:DefaultConnection` in `appsettings.json` if needed.
3. Run:

   ```bash
   dotnet restore
   dotnet run
   ```

   EF Core migrations are applied automatically at startup and the demo dataset is seeded from the model.

### Option B — SQLite (no database server required)

```bash
Database__Provider=Sqlite ConnectionStrings__Sqlite="Data Source=airline.db" dotnet run
```

The SQLite provider uses `EnsureCreated()` (the checked-in migrations target SQL Server).

### Demo account

| Role | Email | Password |
|------|-------|----------|
| Admin | `demo@example.com` | `ChangeMe123!` |

The demo password is stored as a PBKDF2 hash; the plain-text column is kept only for legacy databases and is upgraded automatically on first boot. **Change or remove the demo account before going live.**

## Configuration

| Key | Purpose | Default |
|-----|---------|---------|
| `ConnectionStrings:DefaultConnection` | SQL Server connection string | LocalDB/Express |
| `ConnectionStrings:Sqlite` | SQLite connection string | `Data Source=airline.db` |
| `Database:Provider` | `SqlServer` or `Sqlite` | `SqlServer` |
| `Database:ApplyMigrationsOnStartup` | Apply migrations / EnsureCreated at boot | `true` |
| `Jwt:Key` | HMAC signing key, **32+ characters** | dev-only fallback in Development |
| `Jwt:Issuer` / `Jwt:Audience` | Token issuer/audience validation | `SkyPulse` / `SkyPulseApi` |

In production set `Jwt:Key` (and the connection string) through environment variables or a secret manager — the app refuses to start outside Development without a valid key.

Example environment variables:

```
ConnectionStrings__DefaultConnection=Server=...;Database=AirlineReservationDb;User Id=...;Password=...;TrustServerCertificate=True
Jwt__Key=<64 random characters>
ASPNETCORE_ENVIRONMENT=Production
```

## Project structure

```
Controllers/            MVC portal + REST API controllers
Areas/Admin/            Operations console (dashboard, flights, bookings, users, policies)
Services/               ReservationService (booking/seat/payment rules), background jobs, DB initialiser
Models/                 EF Core entities, view models, error model
Data/                   ApplicationDbContext + design-time factory
DTOs/                   API request/response contracts
Migrations/             EF Core migrations (SQL Server)
Views/                  Razor views (public site, booking flow, account, profile)
wwwroot/                CSS, JS, bundled client libraries
tests/                  xUnit + WebApplicationFactory integration tests
docs/AUDIT-REPORT.md    Full audit findings and remediation notes
```

## Booking rules (enforced in `ReservationService`)

- A confirmed purchase requires a valid card number (12–19 digits); only the last four are stored (`CreditCardNumberMasked`), and card details are never persisted in the session.
- Fare holds (blocked tickets) are only allowed when departure is **more than 14 days** away. Holds expire automatically 14 days before departure and release their seats.
- Seats are reserved inside a database transaction, so concurrent purchases cannot oversell a flight.
- Passenger categories are derived from the adult/child/senior split (a tampered form cannot reclassify a child as an adult).
- Cancellations follow the admin-managed `CancellationRules` day bands; refund payments are recorded against the booking.
- Rescheduling releases the original seats, keeps the original booking for audit (`Rescheduled`), creates a new booking with the passengers, and records a charge/refund for any fare difference.
- SkyMiles are awarded on purchase and reversed on cancellation; every change is written to `SkyMilesTransactions`.
- Admin status overrides also maintain seat inventory (cancel → seats released, reactivate → seats re-reserved; rescheduled bookings cannot be reactivated).

## REST API (JWT)

Mutating endpoints require `Authorization: Bearer <token>`; admin endpoints additionally require the `Admin`/`Clerk` role.

| Method | Route | Notes |
|--------|-------|-------|
| POST | `/api/auth/register` | Creates a member and returns a token |
| POST | `/api/auth/login` | Returns `{ token, expiresAt, role }` |
| POST | `/api/flights/search` | Origin/destination names + departure date; returns flights **with `flightId`** |
| GET | `/api/flights/{flightNumber}/details?date=` | Public flight status |
| GET | `/api/cities/resolve?name=` | City lookup |
| GET | `/api/routes/find?originCityId=&destinationCityId=` | Connecting routes |
| GET | `/api/profile` | Authenticated profile (never includes credentials) |
| PUT | `/api/profile` | Updates profile; cards are stored masked |
| GET | `/api/profile/skymiles` | Balance + history |
| POST | `/api/bookings/buy` | Purchase (card required) |
| POST | `/api/bookings/block` | 14-day fare hold |
| POST | `/api/bookings/{id}/confirm?blockingNumber=` | Confirms a hold |
| DELETE | `/api/bookings/{id}/cancel` | Cancels + returns refund |
| GET | `/api/bookings/{id}/status` | Owner-only booking details |
| PUT | `/api/bookings/{id}/reschedule?newFlightId=` | Moves an active booking |
| POST | `/api/payments/charge` | Admin/Clerk only; JSON body, card is masked |
| POST | `/api/payments/refund` | Admin/Clerk only; cannot exceed collected amount |
| GET | `/api/notifications/pending` | Admin/Clerk only |
| GET | `/api/admin/reports/*` | Occupancy, revenue, vacant seats, frequent travelers, cancellations |


## Security hardening applied

- Removed the hard-coded JWT signing fallback in production; issuer/audience/lifetime are validated.
- Antiforgery tokens on every MVC POST, POST-only sign-out, session fixation mitigation on login.
- Login/registration rate limiting (`auth` policy: 10 requests/minute/IP) and a small delay on failures.
- Role-based authorization on admin MVC + API surfaces; booking/status queries are scoped to the signed-in user.
- `[JsonIgnore]` on `Password`/`PasswordHash`, masked card storage/display, no card data in URLs or session drafts.
- Security headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`), HTTPS redirection, HSTS outside Development.
- Friendly 400/401/403/404/429 error pages; unknown routes return a real 404 status.

## Tests

```bash
dotnet test tests/AirlineReservation.Tests/AirlineReservation.Tests.csproj
```

28 tests cover page rendering, the end-to-end purchase flow, card requirement, seat/oversell rules, fare-hold windows, refunds, reschedules, admin overrides, JWT authentication and API authorization. The suite runs against in-memory SQLite and needs no database server.

## Production checklist

1. Set a strong `Jwt:Key` and a SQL Server connection string via environment variables/secrets.
2. Set `ASPNETCORE_ENVIRONMENT=Production` so HSTS and the exception handler are active.
3. Terminate TLS at the reverse proxy and forward `X-Forwarded-Proto` (`UseForwardedHeaders` if behind a proxy/load balancer).
4. Run `dotnet ef database update` (or keep `Database:ApplyMigrationsOnStartup=true` for a single instance). Disable startup migrations when scaling out and run them as a deployment step.
5. Replace the in-memory session/distributed cache and rate limiter with Redis-backed equivalents if you run more than one instance.
6. Change or delete the demo admin account; configure real payment processing instead of the demo checkout.
7. Configure structured logging/alerting and scrape `/health`.
8. Take regular SQL Server backups and review the admin cancellation policies.

## Known limitations

- The search UI exposes round-trip dates, but booking currently sells the outbound leg only (itinerary/multi-leg pricing is modelled but not wired to the checkout).
- Email/SMS delivery is represented by `Notifications` rows; no external provider is integrated.
- Payment processing is a demo (no PSP call); only masked references are stored.
- In-memory session/rate limiting assume a single application instance.

