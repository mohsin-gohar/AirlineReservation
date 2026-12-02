# Project Synopsis

**Title:** Airline Reservation System
**Stack:** C# .NET 8, ASP.NET Core MVC, Razor, EF Core, SQL Server.
**Domain:** Flight availability (direct + connecting), cabin selection, one-way/round-trip booking, block/confirm, cancel/refund, reschedule, SkyMiles, notifications, admin.

**Highlights**
- Single source of truth for fares and inventory.
- Whole-journey integrity for round-trip and connecting itineraries.
- Correct refunds and proportional SkyMiles reversal (Phase 17 fix).
- Server-side validation, RBAC, idempotency, optimistic concurrency.
- 33 automated tests; full academic documentation in `SUBMISSION/`.

**Status:** Conditionally ready — executed mandatory checks pass; SQL Server/CI/E2E and extended cabins are explicitly unverified/out of scope (see Final Checklist).