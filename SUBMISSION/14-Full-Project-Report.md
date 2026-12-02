# Full Project Report

## 1. Introduction
A web-based Airline Reservation System built with ASP.NET Core 8 MVC, Razor, EF Core and SQL Server (in-memory provider for development/tests).

## 2. Architecture
- **Controllers** (MVC + Areas/Admin + API) → **Services** (ReservationService, FlightSearchService, FareCalculator, background workers) → **EF Core** → **SQL Server**.
- Background services: `ReservationBackgroundService` (hold expiry, notifications), `DbInitializer` (migrate/seed).

## 3. Key Correctness Properties (Phase 17)
- **Atomic inventory:** RowVersion concurrency; seats adjusted on every leg in one SaveChanges.
- **Quote = charge:** single `FareCalculator` used by search, booking, reschedule.
- **Whole-journey lifecycle:** round-trip/connecting bookings share an `Itinerary`; confirm/cancel/expire operate on the group.
- **Refund correctness:** percentage of actual net charge (no per-leg double count); SkyMiles proportional.
- **Security:** password hashing, masked payments, anti-forgery, rate limiting, RBAC, production provider gates.

## 4. Testing
33 xUnit tests (see Unit Testing Checklist). `dotnet build` 0/0; `dotnet test` 33/33.

## 5. Limitations
See Final Checklist — SQL Server/CI/real SMTP/browser E2E and extended cabin classes / connecting-booking normalisation are not executed/implemented here.

## 6. Conclusion
The executed scope meets the mandatory Aptech requirements with evidence; remaining items are explicitly flagged, not hidden.