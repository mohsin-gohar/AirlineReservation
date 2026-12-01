# PHASE 0 — REPOSITORY INVENTORY

**Audit owner:** OpenCode — Principal Software Architect & Lead QA Engineer
**Mode:** READ-ONLY

---

## 1. Top-Level Structure

```
AirlineReservation/
├── Controllers/
├── Areas/
├── Data/
├── DTOs/
├── Migrations/
├── Models/
├── Services/
├── Views/
├── wwwroot/
├── appsettings.json
├── appsettings.Development.json
├── AirlineReservation.csproj
├── Program.cs
├── Properties/
├── README.md
└── *.log
```

---

## 2. Application Source Files (first-party)

### Root

| File | Purpose |
|---|---|
| `AirlineReservation.csproj` | .NET 10, ASP.NET Core MVC project file |
| `Program.cs` | Composition root, DI, middleware, auth, routing, seeding |
| `appsettings.json` / `appsettings.Development.json` | Configuration |
| `Properties/launchSettings.json` | Launch profiles |
| `README.md` | Documentation |

### Controllers (`Controllers/`)

| File | Purpose |
|---|---|
| `AccountController.cs` | Register / Login / Logout |
| `BookingController.cs` | Create / Confirm / Cancel / Reschedule / CheckIn / Status / TicketOptions / MyBookings |
| `FlightController.cs` | Search / Results / Details / Status |
| `HomeController.cs` | Public pages |
| `NewsletterController.cs` | Newsletter subscription |
| `ProfileController.cs` | User profile management |
| `ApiControllers.cs` | Public API |
| `ApiBookingControllers.cs` | Booking API |
| `ApiAdminControllers.cs` | Admin API |

### Admin Area (`Areas/Admin/`)

| File | Purpose |
|---|---|
| `AdminAuthorizeAttribute.cs` | Admin gate |
| `ApiAdminControllers.cs` | Admin API (uses Clerk permission) |
| `BookingsController.cs` | Admin booking management |
| `CancellationPolicyController.cs` | CRUD |
| `DashboardController.cs` | Admin dashboard |
| `FlightsController.cs` | Flight CRUD |
| `UsersController.cs` | User management |

### Views

| Area | Files |
|---|---|
| `Views/Home/` | Index, About, Contact, Destinations, Offers, Privacy, Dashboard |
| `Views/Flight/` | Search, Results, Details, Status |
| `Views/Booking/` | Create, TicketOptions, Status, MyBookings, Reschedule, CheckIn |
| `Views/Account/` | Login, Register |
| `Views/Profile/` | Index, Edit |
| `Views/Shared/` | Layout, Error, ValidationScriptsPartial |
| `Areas/Admin/Views/` | Bookings, CancellationPolicy, Dashboard, Flights, Users, Shared |

### Domain / Data

| File | Purpose |
|---|---|
| `Models/Entities.cs` | EF Core entities |
| `Models/ViewModels.cs` | View models |
| `Models/ErrorViewModel.cs` | Error handling |
| `Data/ApplicationDbContext.cs` | DbContext |
| `DTOs/ApiDtos.cs` | API DTOs |

### Services

| File | Purpose |
|---|---|
| `Services/ReservationService.cs` | Reservation business logic |
| `Services/ReservationBackgroundService.cs` | Background notifications / blocking expiry |
| `Services/DbInitializer.cs` | DB seeding |

### Migrations

| Migration | Purpose |
|---|---|
| `20260909155108_InitialCreate` | Initial schema |
| `20260909165824_BookingEmergencyContact` | Emergency contact |
| `20260909172143_SeedReferenceData` | Seed data |
| `20260910200340_CheckInAndNewsletter` | Check-in + newsletter |
| `20260910120000_CheckInAndNewsletter.Designer.cs` | Designer for above |
| `ApplicationDbContextModelSnapshot.cs` | Current model snapshot |

---

## 3. Static Assets

- CSS: `account.css`, `admin.css`, `base.css`, `booking.css`, `components.css`, `extras.css`, `flights.css`, `home.css`, `marketing.css`, `motion.css`, `navbar.css`, `site.css`, `tickets.css`
- JS: `wwwroot/js/site.js`
- Lib: bootstrap, jquery, jquery-validation, jquery-validation-unobtrusive

---

## 4. Logs (present in repo root, not application source)

- `app-err.log`, `app-run.log`, `err2.log`, `run2.log`

These are runtime logs accidentally committed to the repository and were noted as a hygiene issue.

---

## 5. Excluded from Logic Review (but audited)

- `bin/` and `obj/` directories — generated artifacts, excluded from logic review.
- `wwwroot/lib/` — vendored third-party assets; dependency versions audited, licensing noted.

---

## 6. Audit Notes

- Build verification was initiated (`dotnet build`) — result pending at time of writing.
- No source file was modified during Phase 0.
