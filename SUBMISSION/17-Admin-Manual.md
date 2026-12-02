# Admin Manual

Admin/Clerk access is at `/Admin` (roles `Admin`, `Clerk`; enforced by `AdminAuthorizeAttribute`).

## Dashboard
- `/Admin/Dashboard` — KPIs and recent activity.

## Flights
- `/Admin/Flights` — create/edit flights. Origin/Destination city are required; the controller removes them from ModelState validation and validates manually (fixes the "OriginCity field required" defect).
- Inventory (`EconomySeats`, `BusinessSeats`), fares and schedules are managed here.

## Bookings
- `/Admin/Bookings` — view and audit bookings across all users.

## Users
- `/Admin/Users` — manage registered users and roles.

## Cancellation Policies
- `/Admin/CancellationPolicy` — maintain the day-range → refund-% table used by cancellation.

## Reports
- `/Admin/Reports` — revenue, refunds, occupancy and booking audit.

## Rules
- Only Admin/Clerk may access the area; API admin endpoints enforce the same RBAC.
- Production requires a real payment provider and notification provider (startup guard).