# SkyPulse Airlines — Audit & Remediation Report

**Date:** 2026-10-22
**Scope:** whole repository (ASP.NET Core 10 MVC + REST API + EF Core + Razor views + client assets)
**Method:** static review of every source file, clean build, EF model/migration validation (`has-pending-model-changes`, SQL script generation), live runtime smoke tests against SQLite, and an automated xUnit/WebApplicationFactory suite (28 tests).

---

## 1. Critical (blocked build or core flow)

| # | Finding | Impact | Fix |
|---|---------|--------|-----|
| 1 | Two migration classes named `CheckInAndNewsletter` (`20260910120000...Designer.cs` was an orphan designer with no migration body) | **Project did not compile** (`CS0579`, `CS0111`) | Removed the orphan designer; build is clean |
| 2 | `Booking/Create` and `Booking/TicketOptions` used a tuple `@model (BookingRequest, Flight)` with `asp-for="Request.*"` | Tag helpers evaluate model metadata at runtime; tuple fields are not MVC properties → runtime failure on the booking page. Posting also used the `Request.` prefix while the action bound an unprefixed `BookingRequest`, so nothing bound | Introduced `BookingFlowViewModel`, updated views/controller, bound with `[Bind(Prefix = "Request")]` |
| 3 | Purchase never validated or used the card number. The card was entered on the review step but the server read the draft from session (which never contained it) | Tickets could be “bought” with no payment details | Card is validated (12–19 digits), read from the POST, masked for storage, and never written to the session draft |
| 4 | `/api/payments/charge` and `/refund` were `[Authorize]` (any member) and accepted arbitrary booking IDs/amounts; the card number was a **query-string parameter** | Any user could fabricate charges/refunds on any booking; card data leaked into logs/proxies | Admin/Clerk-only, JSON request bodies, positive-amount validation, refund capped at collected-minus-refunded |
| 5 | API and admin endpoints serialized EF `User` entities (`PasswordHash`, legacy `Password`) | Credential hash disclosure | `[JsonIgnore]` on both properties + explicit projections on profile/admin responses |
| 6 | Seat inventory corruption: admin booking-status overrides did not release/reserve seats; a rescheduled booking could be reactivated; API override had the same flaw | Overselling / phantom inventory | Centralised `ReservationService.SetStatusAsync` with seat-safe transitions |
| 7 | Admin flight create/edit could not succeed: non-nullable navigation properties were treated as implicitly required, empty `Duration` raised a binding error even though it is derived; `db.Update(flight)` wiped `OriginAirportId`/`DestinationAirportId` that the form does not post | Flight CRUD broken or silently destructive | Suppressed implicit required for non-nullable reference types, derive + clear `Duration` error, copy only posted fields from the existing entity |
| 8 | No transaction around seat checks/deductions | Concurrent purchases could oversell a flight | Allocation and booking writes run in a database transaction |

## 2. High

| # | Finding | Fix |
|---|---------|-----|
| 9 | `ConfirmAsync` ignored the 14-day hold expiry; API `confirm` ignored the booking `id` | Expiry enforced; API validates ownership + id + blocking number |
| 10 | JWT signing fell back to a hard-coded key even in Production; issuer/audience not validated; token generation did not set issuer/audience | Production now refuses to start without a 32+ char `Jwt:Key`; issuer/audience/lifetime validated; tokens carry `iss`, `aud`, `sub`, `jti` |
| 11 | Migrations ran in a `BackgroundService` racing the first requests (`Invalid column name 'CheckedInAt'` in the shipped logs) | Startup initialisation is synchronous, retried up to 5 times, and configurable (`Database:ApplyMigrationsOnStartup`) |
| 12 | Demo seed flights 3–6 were dated Sept/Oct 2026 (now in the past) → “Offers” empty and several routes unbookable | Seed dates moved to 2030 with a dedicated migration (`RefreshDemoFlightDates`) |
| 13 | Cancellation reports summed the **ticket price** instead of the refunded amount | Dashboard and API now aggregate refund `Payment` rows per booking |
| 14 | Occupancy report divided booked seats by *remaining* seats, understating load | Capacity = remaining + booked; percentages now correct |
| 15 | `POST /api/flights/search` omitted `flightId` | API clients could not create a booking from search results; `flightId` now returned |
| 16 | `GET /api/bookings/{id}/status` returned 204 for missing/foreign bookings | Returns 404; ownership enforced (verified with a second account) |
| 17 | Passenger type was always `Adult` (hidden field never posted, service trusted input) | Category is derived from the adult/child/senior split server-side |
| 18 | Credential endpoints had no throttling; login had no failure delay | Fixed-window rate limiter (`auth`: 10/min/IP) + 250 ms failure delay + generic error message |
| 19 | Email uniqueness was case-sensitive (SQLite) / inconsistent; registration stored mixed-case addresses | All emails normalised to lower-case and compared case-insensitively |
| 20 | Public “look up by reference” handled missing bookings by rendering a blank page | Friendly validation message and real 404/error statuses |
| 21 | Newsletter subscription could throw on a concurrent duplicate | Unique-index race caught and treated as success; proper `MailAddress` validation |
| 22 | Transitive package `System.Security.Cryptography.Pkcs` 9.0.11 had a high-severity advisory (NU1903) | Pinned 10.0.13 (advisory-free) |

## 3. Medium / hygiene

- POST-only sign-out with antiforgery (previously a GET link, CSRF-able).
- Session cookie hardened (`HttpOnly`, `SameSite=Lax`, 2-hour idle timeout); session cleared before login to avoid fixation.
- Security headers added (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`); HSTS outside Development.
- `/health` endpoint added for probes.
- Friendly status-code pages for 400/401/403/404/429.
- `AdminAuthorize` continues to guard the MVC operations area; API admin routes keep `[Authorize(Roles=...)]`.
- Flight/departure comparisons unified on local time (flights store local date + time-of-day) — the background hold-expiry job previously mixed `UtcNow` with local departure times.
- SQLite support for local dev/tests (decimal→REAL, `TimeSpan`→ticks) without touching the SQL Server model; design-time factory added so `dotnet ef` never boots the web host.
- Repo hygiene: `.gitignore` added; `bin/`, `obj/`, log files and local databases are no longer tracked.
- README replaced with setup, configuration, API and deployment documentation.

## 4. Verification evidence

- `dotnet build` — **0 errors, 0 warnings**.
- `dotnet ef migrations has-pending-model-changes` — *No changes have been made to the model since the last migration.*
- `dotnet ef migrations script` — valid SQL Server script generated for all migrations.
- `dotnet test` — **28/28 passed** (pages, purchase flow, card requirement, oversell, hold window, refunds, reschedule, admin override, JWT auth, API roles).
- Live smoke test (SQLite): all public pages 200, 404 page returns 404, admin area redirects anonymous users, API returns 401/403 as expected.
- Live booking flow: JFK→LAX purchase (`AW-845296`), hold/confirm (`BLK-533055` → `AW-251169`), cancellation with 100% policy refund, reschedule to a newly created `AR777` (seats 120→119 / 100→99, refund 130.99), online check-in, admin cancellation restoring seats and SkyMiles.
- API: token login works with issuer/audience validation; profile response contains no credential fields; foreign-user booking access returns 404; unauthenticated payments return 401 and member-role payments 403.

## 5. Recommended next steps (out of scope)

1. Real payment-gateway integration (currently a demo charge record) and PCI scope review.
2. Redis-backed session/distributed cache + rate limiting for multi-instance deployments.
3. Round-trip / multi-leg checkout wired to the existing `Itinerary` model.
4. Email/SMS dispatch for the `Notifications` queue.
5. CI pipeline: `dotnet build -warnaserror`, `dotnet test`, `dotnet ef migrations script` artefact, container image + health probe.
6. Add application monitoring (OpenTelemetry/Application Insights) and audit-log retention policy.

