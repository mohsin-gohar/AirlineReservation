# Interface Design Document

## Public (Guest / Member)
| Route | Method | Purpose |
|---|---|---|
| `/` | GET | Home / marketing |
| `/Flight/Search` | GET | Search form |
| `/Flight/Results` | GET | Availability results (direct + connecting, onward + return) |
| `/Account/Register` | GET/POST | Registration (all profile fields) |
| `/Account/Login` | GET/POST | Login |
| `/Booking/Create` | GET | Passenger details step |
| `/Booking/PassengerDetails` | POST | Validate + park draft |
| `/Booking/TicketOptions` | GET | Block vs Buy |
| `/Booking/Block` / `/Booking/Buy` | POST | Reserve / purchase |
| `/Booking/Status` | GET | Booking / boarding pass status |
| `/Booking/MyBookings` | GET | Member's bookings |
| `/Booking/Confirm` | POST | Confirm a blocked hold |
| `/Booking/Cancel` | POST | Cancel a journey |
| `/Booking/Reschedule` | GET/POST | Reschedule (confirmed only) |
| `/Booking/CheckIn` | GET/POST | Check-in |

## Admin Area (`/Admin/...`)
Dashboard, Flights (CRUD), Bookings, Users, Cancellation Policies, Reports. Guarded by `AdminAuthorizeAttribute` (Admin/Clerk roles).

## API
`/api/...` JSON endpoints with DTOs and RBAC (see Controllers/ApiControllers.cs, ApiBookingControllers.cs, Areas/Admin/Controllers/ApiAdminControllers.cs).

## Validation
Server-side DataAnnotations + explicit guard clauses; client hints are never trusted. Anti-forgery tokens on all POSTs; rate limiting on public lookups.