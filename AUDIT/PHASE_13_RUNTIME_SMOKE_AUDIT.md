# Phase 13 — Runtime Smoke + Production-Level Audit (not a full penetration test)

**Date:** 2026-12-02  
**Environment:** local **Development**, **EF Core InMemory**, **sandbox**, http://localhost:5180. **Not SQL Server. Not production.**  
**Method:** dotnet restore + dotnet build AirlineReservation.sln --no-restore --nologo (0/0) + dotnet test (19/19) + **in-app Chromium**: navigate real pages, scroll, inspect scrollWidth, console level=error, document.title, button/link/form counts, role/aria, click trip/login. **Not** exhaustive clicking every destructive POST on every page; **not** real E2E; **not** pixel inspection.

## What was actually checked
**Public pages** rendered, no horizontal overflow (scrollW<=innerW), no console errors (except expected 404 Failed to load resource on not-found): /, /Home/Destinations, /Home/Offers, /Home/About, /Home/Contact, /Home/Privacy, /Flight/Search, /Flight/Status, /Flight/Details/1, /Flight/Details/99999, /Account/Login, /Account/Register, /Account/Logout, /Home/Error, /Home/StatusPage, /this-does-not-exist. 404 branded. 

**Authenticated profile/booking** rendered: /Profile, /Profile/Edit, /Booking/MyBookings, /Booking/CheckIn, /Booking/Status, /Booking/Reschedule/1. 

**Admin/Clerk-style pages** rendered as logged-in demo Admin; no overflow/no console errors: /Admin, /Admin/Dashboard, /Admin/Flights, /Admin/Bookings, /Admin/Users, /Admin/CancellationPolicy, /Admin/Reports/Occupancy/Revenue API not MVC. /Admin/Reports added but **not verified**. 

**Trip toggle** click oundtrip sets [name=TripType]=RoundTrip. Flight/Search banner exists. **ole=tablist/tab.** no onsubmit. #confirmModal. data-confirm. 

**Forms** present real sp-action/
ame, antiforgery. PassengerDetails item1. (Not submitted every form; Phase 12 sandbox booking already verified earlier.)

## Actual findings (not all fixed in this pass)
| ID | Severity | Finding | Status |
|---|---|---|---|
| PT-13-001 | Medium | /Admin/Reports MVC added but not rendering verified in this runtime pass; API /api/admin/reports/* separate. | OPEN |
| PT-13-002 | Low | AccountController.Logout GET no [ValidateAntiForgeryToken]; logout CSRF not hardened; admin uses GET links. | OPEN |
| PT-13-003 | Medium | PreferredCreditCard legacy MVC still stores raw-ish payment string; API safe but not all app. | OPEN |
| PT-13-004 | High | ApplicationDbContext.HasData known dev admin seed in migrations; production secure admin provisioning not verified. | OPEN |
| PT-13-005 | High | Real SQL Server/LocalDB/Docker not available; no SQL migration/integration. | OPEN |
| PT-13-006 | High | No real payment provider + external compensation/reconciliation. | OPEN CF-004 |
| PT-13-007 | High | CF-002 round-trip paired booking not implemented; return leg disabled. | OPEN |
| PT-13-008 | Medium | UI-012 residual contrast/heading; no full axe/real SR. | OPEN |
| PT-13-009 | Medium | No full E2E; no real-device; no viewport emulation. | OPEN |
| PT-13-010 | Low | External Unsplash not all localized; hero + banner local. | OPEN |
| PT-13-011 | Low | CancellationRule/AdminBooking not DTO-hardened. | OPEN |

## Production-level verdict
**NOT production-ready.** Build 0/0, tests 19/19, redesign, security hardening, CI added. But real SQL Server + migration, real payment + reconciliation, real notifications, CSRF logout, production admin provisioning, full security review, full E2E, accessibility, real-device, CF-001/002/004, PreferredCreditCard, /Admin/Reports runtime are **not** verified. **Do not push/merge/deploy without approval.**
