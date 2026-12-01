# UI Redesign — Page-to-Component Mapping

**Phase 12 visual redesign.** No business-logic change. Public `_Layout.cshtml` + `Admin _AdminLayout.cshtml` retheme; `aviation.css` loaded last. Existing partials preserved.

## Shared components (reused)
| Component | File | Notes |
|---|---|---|
| Public layout + two-level header + footer | `Views/Shared/_Layout.cshtml` | `.av-top-strip`, sticky `.site-nav`, skip-link, `<main id="main">`, `#confirmModal`, `#toastStack`, skeleton. `nav-overlay` removed. aviation.css. |
| Admin layout | `Areas/Admin/Views/Shared/_AdminLayout.cshtml` | `#adminSidebar`, `#adminScrim`, `<main id="adminMain">`, skip-link, `#confirmModal`, role-gated nav. aviation.css. |
| Flight card | `Views/Flight/_FlightCard.cshtml` | restyled; cabin/seat/fare context preserved; CF-002 not paired. |
| Validation | `Views/Shared/_ValidationScriptsPartial.cshtml` | unchanged. |
| Error / status | `Views/Shared/Error.cshtml`, `Views/Shared/StatusCode.cshtml` | 404/403 branded. |
| Design tokens | `wwwroot/css/aviation.css` | `:root` retheme + component restyle; loaded last. |

## Public pages
| Page | Route | Layout | Redesign |
|---|---|---|---|
| Home | `/` | public | **Hero two-column** `hero-editorial`, local `aviation-hero.jpg`, CTAs Flight status, hero-supporting; search module + cabin + seniors; trust/value (existing); destinations; how-it-works; featured (DB); newsletter; footer. CF-002 note. |
| Flight Search | `/Flight/Search` | public | restyled; `role=tablist/tab`; real `ViewBag.Cities/SeatClasses`; `SeatClassId`. |
| Flight Results | `/Flight/Results` | public | `.flight-card` restyled; filters; empty; `TripType`/`IsReturnLeg`; CF-002 honest. |
| Flight Details | `/Flight/Details/{id}` | public | restyled; not removing cabin/seat. |
| Flight Status | `/Flight/Status` | public | restyled. |
| Destinations | `/Home/Destinations` | public | restyled. |
| Offers | `/Home/Offers` | public | restyled. |
| About | `/Home/About` | public | restyled. |
| Contact | `/Home/Contact` | public | restyled. |
| Privacy | `/Home/Privacy` | public | restyled. |
| Login | `/Account/Login` | public | restyled; password toggle existing; **demo creds gated `IsDevelopment()`**; no prod exposure. |
| Register | `/Account/Register` | public | restyled. |
| Booking Create / Passenger | `/Booking/Create` | public | stepper; pax cards; emergency; hidden context; restyled; preserve binding. |
| Ticket Options | `/Booking/TicketOptions` | public | stepper; pricing comparison; hidden `Request.X`; `FarePerTraveler/TotalPrice`; sandbox; idempotency. |
| Booking Status / Confirmation | `/Booking/Status` | public | prominent booking reference; dynamic `SeatClassId`; restyled. |
| My Bookings | `/Booking/MyBookings` | public | status badges; restyled; cancel/reschedule `data-confirm`. |
| Check-in | `/Booking/CheckIn` | public | restyled. |
| Cancellation | `/Booking/Cancel` (POST) + policy | public | refund policy + amount; `data-confirm`. |
| Reschedule | `/Booking/Reschedule` | public | `FaresByFlightId`, `SeatClassName`, actual delta; cabin carried. |
| Profile | `/Profile` | public | summary; edit; SkyMiles; restyled. |
| Profile edit | `/Profile/Edit` | public | restyled. |
| SkyMiles | `/Profile` (SkyMiles) | public | balance + activity real records. |
| 404 / 403 | `/Home/StatusPage` re-exec | public | `StatusCode`. |

## Admin (`/Admin`, `Areas/Admin`)
| Page | Redesign |
|---|---|
| Dashboard | KPI real DB; charts; clean. (`Dashboard`) |
| Flights | list + create/edit restyled; responsive; `data-confirm`. |
| Bookings | readable; cabin; `SeatClassId`; `data-confirm`; responsive. |
| Users (Admin only) | listing + profile; server auth. |
| CancellationPolicy (Admin only) | CRUD; `data-confirm` modal (removed `onsubmit`); responsive. |
| Reports | existing supported reports restyled. (if present) |
| Clerk | Clerk sees only authorized `AdminAuthorize(Admin,Clerk)`; Admin-only hidden **and** server-enforced. |

## Carry-forwards kept open
CF-001/BUG-006, CF-002, CF-003, CF-004, UI-012, real SQL Server, full E2E, real-device. UI redesign does not close them.
