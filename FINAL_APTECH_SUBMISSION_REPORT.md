# Final Aptech Submission Report

**Project:** Airline Reservation System (SkyPulse)  
**Target:** stable, demonstrable Aptech academic submission/demo (**not** production-ready, **not** live-deployed)  
**Date:** 2026-12-10  
**Branch:** admin-panel-improvements  
**Final commit: d9a7b7b (branch admin-panel-improvements; verify with `git log -1 --oneline`)

## 1. Project scope and implemented modules
- **Stack:** .NET 8 / ASP.NET Core MVC / Razor / EF Core / SQL Server (or InMemory for demo).
- **Public:** home, flight search/results/details/status, destinations, offers, about/contact/privacy.
- **Account:** register, login/logout, forgot/reset password, profile, dashboard.
- **Booking:** direct/connecting search, one-way/round-trip flow, passenger details, seat selection, hold (block) / buy / confirm, booking status, MyBookings, check-in, reschedule, cancel/refund.
- **Admin:** dashboard, flights, bookings, users, promo codes, cancellation policy, reports.
- **API:** auth/profile/cities/flights/routes/bookings/payments/notifications endpoints (DTO-safe responses, auth/rate-limit/ownership checks).
- **Services:** reservation, flight search, fare calculation, payment orchestration, notification delivery (SMTP/preview), background hold-expiry worker.

## 2. Fresh verification evidence (executed 2026-12-10)
Commands run from F:\.net\AirlineReservation\AirlineReservation:

`powershell
dotnet build AirlineReservation.sln -c Debug --nologo
dotnet test AirlineReservation.Tests\AirlineReservation.Tests.csproj -c Debug --no-build --nologo
dotnet test AirlineReservation.E2E\AirlineReservation.E2E.csproj -c Debug --no-build --nologo
`

Results:
- **Build:** succeeded, **0 Warnings, 0 Errors**.
- **Unit/integration tests:** **206 passed, 7 skipped, 0 failed** (total 213). Skipped tests are SQL Server integration tests (no SQL Server configured).
- **Chromium E2E:** **41 passed, 0 failed, 0 skipped**.
- **Working tree:** clean at time of final commit.

## 3. Demo setup and login steps (Windows)
`powershell
dotnet restore AirlineReservation.sln
dotnet build AirlineReservation.sln --no-restore --nologo
dotnet run --project AirlineReservation
`
Open the URL shown in console (default http://localhost:5085).

- **Database (demo):** ppsettings.Development.json uses Database:Provider = InMemory (no SQL Server setup required).
- **Demo login (Development only):** demo@example.com / ChangeMe123!
- Demo credential is shown/provisioned only in Development (HostEnvironment.IsDevelopment() / dev-only seeding). Production provisioning uses Admin:Email / Admin:Password config; demo credentials are not enabled by Production code path.

## 4. Known limitations
- This is an academic submission demo, not production-ready.
- SQL Server integration tests are skipped (not passed) without a real SQL Server instance.
- Real SMTP/payment providers, live Redis multi-instance deployment, backups/restore, monitoring/alerting, HTTPS/HSTS production deployment, production-scale load, penetration test, and screen-reader/full keyboard audit were not executed/verified here.
- No live deployment performed. No production DB/env settings changed.

## 5. FR-07 / FR-11 status
- **FR-07 (Cabin class full combinations):** **PARTIAL / BLOCKED**. Economy/Business are implemented; full combination matrix (First/Club/smoking/non-smoking) not implemented because the official Aptech brief is unavailable. No requirements invented.
- **FR-11 (Date-range search; round trip = two tables + checkbox per flight):** **PARTIAL / BLOCKED**. Round-trip search/selection exists, but the exact "two tables + checkbox per flight" UI per official brief is not verified/implemented without the official brief. No requirements invented.

## 6. SQL Server verification limitations
- 7 SQL Server integration tests exist but were **skipped** in this environment (no SQL Server/LocalDB/Docker). They are not reported as passed.
- To run them: configure SQLSERVER_TEST_CONNECTION (or ConnectionStrings:SqlServerTest) to a real SQL Server and run dotnet test AirlineReservation.Tests --nologo.

## 7. Safety / scope compliance
- No changes to main. No push/merge/deploy. No production database/environment settings modified.
- No unnecessary features or rewrites of working modules.
- No production-readiness claim.




