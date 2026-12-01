# UI Page Inventory — Phase 12 Audit

**Date:** 2026-12-01  
**Scope:** All public and Admin/Clerk Razor views, shared layouts, key static assets, and backing controller actions (static audit).

## Legend

- **Status:** `Existing` (view present), `Static-audited` (code read), `Runtime-unverified` (no browser execution in this audit).
- **Auth:** `Public`, `Authenticated`, `Admin`, `Admin/Clerk` (as indicated by controller/attribute/layout usage).
- **Responsive/A11y:** `Review needed` unless runtime verified.

---

## A. Public / Passenger Views

| View | Route / Action (expected) | Auth | Purpose | Key UI Elements | Dependencies / Notes | Status |
|---|---|---|---|---|---|---|
| `Views/Shared/_Layout.cshtml` | Shared layout | Mixed | Global nav, footer, toasts, confirm modal, scripts | Responsive nav toggle, session-aware nav, TempData toasts, confirm modal | Loads all app CSS files incl. `admin.css` globally; Bootstrap/jQuery/validation/site.js | Static-audited |
| `Views/Shared/_ValidationScriptsPartial.cshtml` | Partial | N/A | Validation scripts | jQuery validation scripts | Included where needed | Static-audited |
| `Views/Shared/Error.cshtml` | `Home/Error` | Public | Friendly error page | Request ID, home/search CTAs | No 404/403-specific branded page observed | Static-audited |
| `Views/_ViewStart.cshtml`, `Views/_ViewImports.cshtml` | Infrastructure | N/A | Layout/import setup | — | Standard | Static-audited |
| `Views/Home/Index.cshtml` | `Home/Index` | Public | Landing page + hero search widget | Hero, trip toggle, search form, stats, featured fares, newsletter, trust strip | Uses `data-trip-toggle`, `data-min-today`, `data-count`; external Unsplash images | Static-audited |
| `Views/Home/About.cshtml` | `Home/About` | Public | Brand/about content | Stats counters, promise panel | Static content | Static-audited |
| `Views/Home/Contact.cshtml` | `Home/Contact` | Public | Support channels | tel/mailto links, booking status CTA | No contact form submission workflow | Static-audited |
| `Views/Home/Destinations.cshtml` | `Home/Destinations` | Public | Destination catalog | City cards, book/search CTAs | CTAs go to generic search (no prefill) | Static-audited |
| `Views/Home/Offers.cshtml` | `Home/Offers` | Public | Fare deals | Flight offer cards, select fare | Select fare passes `flightId, adults=1`; no cabin/date context | Static-audited |
| `Views/Home/Privacy.cshtml` | `Home/Privacy` | Public | Privacy policy | Static policy copy | — | Static-audited |
| `Views/Home/Dashboard.cshtml` | `Home/Dashboard` | Authenticated | Passenger dashboard | KPIs, recent bookings table, empty state | Requires session user; table responsiveness review needed | Static-audited |
| `Views/Flight/Search.cshtml` | `Flight/Search` | Public | Flight search form | Trip type, origin/dest text+hidden ids, date/range/return, cabin/pax, validation | JS trip toggle; server-side city resolution/ambiguity handling | Static-audited |
| `Views/Flight/Results.cshtml` | `Flight/Results` | Public | Search results | Sort/filter bar, onward/return lists, cancellation table | Return flights shown but no paired booking flow; client-side sort/filter | Static-audited |
| `Views/Flight/_FlightCard.cshtml` | Partial | Public | Itinerary card | Timeline, price, select fare | `Select fare` hardcodes `adults=1`; cabin not propagated; data attrs for sort/filter | Static-audited |
| `Views/Flight/Details.cshtml` | `Flight/Details/{id}` | Public | Flight details | Detail grid, continue to booking | Hardcodes adults=1; limited cabin/fare detail | Static-audited |
| `Views/Flight/Status.cshtml` | `Flight/Status` | Public | Public flight status lookup | Lookup form, status card, notes | POST + antiforgery; good empty/error states | Static-audited |
| `Views/Booking/Create.cshtml` | `Booking/Create` | Authenticated | Passenger details (step 2) | Passenger cards, emergency contact, trip summary, fare | Missing hidden fields for `IdempotencyKey`, emergency contact in posted model? Emergency contact inputs exist but check binding names; idempotency not posted | Static-audited |
| `Views/Booking/TicketOptions.cshtml` | `Booking/TicketOptions` | Authenticated | Block vs Buy (step 3) | Option cards, block/buy forms, summary | Buy form includes card number only; hidden request fields posted; no idempotency hidden field | Static-audited |
| `Views/Booking/MyBookings.cshtml` | `Booking/MyBookings` | Authenticated | Booking list/manage | Booking cards, confirm/cancel/reschedule/view | Destructive cancel uses `data-confirm`; good empty state | Static-audited |
| `Views/Booking/Status.cshtml` | `Booking/Status` | Public lookup / owner-managed | Ticket/booking status | Lookup form, boarding pass, manage actions | Cabin hardcoded Economy; manage actions owner-only | Static-audited |
| `Views/Booking/Reschedule.cshtml` | `Booking/Reschedule` | Authenticated | Reschedule selection | Alternative flight radio options, submit | JS enables submit on selection; no fare-difference preview in UI | Static-audited |
| `Views/Booking/CheckIn.cshtml` | `Booking/CheckIn` | Authenticated | Online check-in | Eligible bookings, check-in action | Uses `data-confirm`; blocked-hold messaging present | Static-audited |
| `Views/Account/Login.cshtml` | `Account/Login` | Public | Sign in | Email/password form, register link | **Demo admin credentials displayed in UI** | Static-audited |
| `Views/Account/Register.cshtml` | `Account/Register` | Public | Create account | Name/email/password form | Antiforgery + validation | Static-audited |
| `Views/Profile/Index.cshtml` | `Profile/Index` | Authenticated | Profile + SkyMiles | Profile hero, miles, contact, transactions | Shows loyalty history; good empty state | Static-audited |
| `Views/Profile/Edit.cshtml` | `Profile/Edit` | Authenticated | Edit profile | Profile form incl. gender/age/preferred card | Antiforgery + validation; cancel link | Static-audited |

## B. Admin / Clerk Views

| View | Route / Action (expected) | Auth | Purpose | Key UI Elements | Dependencies / Notes | Status |
|---|---|---|---|---|---|---|
| `Areas/Admin/Views/Shared/_AdminLayout.cshtml` | Shared admin layout | Admin/Clerk | Admin shell/nav | Sidebar, topbar, scrim, confirm modal, toasts | Mobile menu button `data-admin-menu`; sidebar a11y limited | Static-audited |
| `Areas/Admin/Views/_ViewStart.cshtml`, `_ViewImports.cshtml` | Infrastructure | N/A | Admin layout/imports | — | Standard | Static-audited |
| `Areas/Admin/Views/Dashboard/Index.cshtml` | `Admin/Dashboard/Index` | Admin/Clerk | Ops dashboard + reports | KPIs, charts, occupancy/frequent/vacant/cancellations, recent bookings | Uses `data-count`, chart bars; table overflow/responsive review needed | Static-audited |
| `Areas/Admin/Views/Flights/Index.cshtml` | `Admin/Flights/Index` | Admin/Clerk | Flight management list | Search filter, table, edit/delete | Delete uses `data-confirm`; table mobile overflow risk | Static-audited |
| `Areas/Admin/Views/Flights/Create.cshtml` | `Admin/Flights/Create` | Admin/Clerk | Create flight | Form grid, validation | `data-min-today` on departure date | Static-audited |
| `Areas/Admin/Views/Flights/Edit.cshtml` | `Admin/Flights/Edit` | Admin/Clerk | Edit flight | Form grid, validation | No `data-min-today` (reasonable for existing records) | Static-audited |
| `Areas/Admin/Views/Bookings/Index.cshtml` | `Admin/Bookings/Index` | Admin/Clerk | Booking management | Search, status filter, override form | Inline override form per row; mobile usability concern; antiforgery present | Static-audited |
| `Areas/Admin/Views/Users/Index.cshtml` | `Admin/Users/Index` | Admin only (controller/attr expected) | User list/stats | Search filter, table | Read-only table; no edit/delete actions visible | Static-audited |
| `Areas/Admin/Views/CancellationPolicy/Index.cshtml` | `Admin/CancellationPolicy/Index` | Admin only | Policy rules list | Search, add/edit/delete | Delete uses inline `onsubmit confirm()` instead of `data-confirm` modal | Static-audited |
| `Areas/Admin/Views/CancellationPolicy/Create.cshtml` | `Admin/CancellationPolicy/Create` | Admin only | Create rule | Form, validation | Antiforgery present | Static-audited |
| `Areas/Admin/Views/CancellationPolicy/Edit.cshtml` | `Admin/CancellationPolicy/Edit` | Admin only | Edit rule | Form, validation | Antiforgery present | Static-audited |

## C. Static Assets / Cross-Cutting UI

| Asset | Purpose | Audit note |
|---|---|---|
| `wwwroot/css/base.css` | Tokens, base, buttons, footer, layout, focus/reduced-motion | Good baseline; has `.page-narrow`/responsive rules |
| `wwwroot/css/navbar.css` | Public nav responsive behavior | Mobile menu JS-driven; breakpoint 991px |
| `wwwroot/css/components.css` | Forms, badges, tables, modals, toasts | Table toolbar responsive at 575px; table overflow handling needs verification |
| `wwwroot/css/motion.css` | Reveal/skeleton/modal/empty states | Reduced motion support present |
| `wwwroot/css/home.css` | Hero/search widget | Search grid collapses 991/575 |
| `wwwroot/css/flights.css` | Flight cards/results/details | Card collapses at 991; timeline min-width can squeeze on small screens |
| `wwwroot/css/booking.css` | Booking steps/forms/options | Layout collapses at 991/575 |
| `wwwroot/css/tickets.css` | Booking cards/boarding pass | Collapses at 767px |
| `wwwroot/css/marketing.css` | Stats/destinations/offers/trust | Responsive grids present |
| `wwwroot/css/account.css` | Auth/profile/reschedule | Auth split collapses at 900px |
| `wwwroot/css/extras.css` | Status/checkin/destinations/offers/newsletter | Responsive at 991/575 |
| `wwwroot/css/admin.css` | Admin shell/tables/forms | Sidebar off-canvas at 991px; `.admin-panel{overflow:hidden}` may clip wide tables |
| `wwwroot/css/site.css` | **Legacy/appears unused** | Not referenced by current layouts; conflicting old styles; cleanup candidate |
| `wwwroot/js/site.js` | Nav, reveals, counters, trip toggle, sort/filter, confirm modal, admin sidebar, charts | Functional but has a11y gaps (sidebar Escape/focus), no global submit-loading guard |

## D. Missing / Expected UI Surfaces Not Observed

| Expected surface | Observation | Risk |
|---|---|---|
| Dedicated admin notifications/failed-delivery UI | Not found in Admin views; Phase 11 added API endpoints only | Operators cannot manage failed notifications from UI |
| 404/403 branded pages | Not observed | Weak error UX/security hardening polish |
| Round-trip paired booking/review UI | Not observed | Phase 5 carryover remains open |
| Password reset / email confirmation UI | Not observed in views | Auth completeness gap (may be out of current scope but note) |
| Booking payment receipt/invoice printable view | Boarding pass/status exists; dedicated invoice view not observed | Minor UX gap |