# Phase 12 — Runtime Verification Evidence

**Date:** 2026-12-01  
**Phase:** 12 (UI/UX, responsive, accessibility, booking-state integrity)  
**Build:** `dotnet build AirlineReservation.csproj --nologo` → **0 warnings, 0 errors** (`TreatWarningsAsErrors=true`)  
**Tests:** `dotnet test ..\AirlineReservation.Tests\AirlineReservation.Tests.csproj` → **16/16 passed** (added `CreateAsync_BooksSelectedCabinAndPersistsBookingContext`)

---

## Environment (honest scope)

- **ASP.NET Core 8, Development** environment.
- **Database:** Development-only **EF Core InMemory** provider (`Database:Provider=InMemory` in `appsettings.Development.json`, gated `environment.IsDevelopment()`). **Production SQL Server path is unchanged.** No SQL Server/LocalDB/Docker available on this machine. Migration `Phase12BookingSeatClass` added for SQL Server.
- **BUG-006 note:** production `HasData` seed uses fixed historical dates. For *runtime verification only*, `DbInitializer.RefreshDemoFlightDatesAsync` (in-memory only) spreads demo flights into the near future. **CF-001 / BUG-006 remains open** for production seeding.
- **Payments:** `SandboxPaymentGateway`, no real card data, no real money. Sandbox booking performed.
- **Browser:** in-app Chromium; accessibility via **Lighthouse**; no real-device testing; no full Playwright E2E suite.
- **Viewport limitation:** this browser toolset does **not** expose viewport emulation or resize-to-375/768. Responsive verification = presence of breakpoints + DOM overflow checks + an iframe harness artifact; **not** a claim of pixel-perfect real-device testing. See `evidence/responsive-harness.png`.

---

## Automated

| Check | Result |
|---|---|
| `dotnet build ... --nologo` | succeeded, 0/0 |
| `dotnet test ...` | Passed 16, Failed 0 |
| EF migration | `20261201174422_Phase12BookingSeatClass`, `SeatClassId int NOT NULL defaultValue 1`, snapshot updated |

### New test
`AirlineReservation.Tests.ReservationServiceTests.CreateAsync_BooksSelectedCabinAndPersistsBookingContext`
- Business cabin `SeatClassId=2`, 2 adults
- emergency contact persisted
- total `900` (business 500 × 2 × 0.9 21-day advance discount)
- BusinessSeats 10→8, EconomySeats unchanged

---

## Runtime browser checks (observed, not inferred)

### Booking flow (sandbox)
1. `GET /Booking/Create?flightId=1&adults=1&...&seatClassId=1` → `PassengerDetails` rendered.
2. Form fields render `Item1.*` (tuple `(BookingRequest Request, Flight Flight)`); **model binding fixed** by naming action param `item1` (`var request = item1;`).
3. Hidden context present: `FlightId`, `NumberOfAdults/Children/Seniors`, `SeatClassId`, `TripType`, `IdempotencyKey`, `EmergencyContactName`, `EmergencyContactPhone`.
4. Submit → `POST /Booking/PassengerDetails` → `/Booking/TicketOptions`. **Emergency contact preserved.**
5. Idempotency key **32-hex** preserved across Create→TicketOptions→Buy; server re-validates `IsValidIdempotencyKey` + `NormalizeSeatClass`; draft not removed until success.
6. `TicketOptions` total uses `req.FarePerTraveler`/`req.TotalPrice`, not `flight.TicketPrice`. Economy $329.99; Business 2× $649.99=$1,299.98.
7. `POST /Booking/Buy` → `/Booking/Status/1`, **`CABIN Economy` dynamic**, confirmation `AW-374953`, `Total paid`, no console errors. Draft cleared only on success.
8. `PassengerType` rebuilt server-side; `Flight.SeatClassId` persisted; cabin-aware seats; `FareCalculator` shared.

### Cabin/search propagation
- `FlightController.Search` GET now sets `ViewBag.Cities` + `ViewBag.SeatClasses` (cabin `<select>` populated, `SeatClassId=1` default).
- `FlightController.Results` sets `itinerary.TripType`; return legs `TripType=RoundTrip` + `IsReturnLeg=true`.
- `_FlightCard` `data-cabin=biz/eco`, `isBusiness`, `seatsLeft`, cabin label, `data-price`, `asp-route-seatClassId/tripType`, adults/children/seniors.
- Client cabin filter uses `data-cabin` exact match. **CF-002 not implemented.**

### Reschedule
- `RescheduleViewModel` + `FaresByFlightId`; alternatives filtered by booked cabin seats; `SeatClassId` + emergency contact carried; seat release/rebook via `FareCalculator.AdjustSeats`; `SeatClassName`.

### Admin B2/B1/C2/C3
- sidebar `aria-expanded/controls/label`, `<main id=adminMain tabindex=-1>`, skip link, scrim aria, `role` preserved.
- keyboard test observed: open `aria-expanded=true`, `admin-nav-open`, `scrim.on`, focus→first panel link; `Escape`→closed + `aria-expanded=false` + restore focus + `admin-nav-open=false`.
- `.admin-panel` responsive `overflow-x:auto`; `data-confirm`; **no `[onsubmit]`**; `#confirmModal`.
- submit guard + `is-loading` + `aria-busy` + `pageshow` reset.
- contrast raised; Lighthouse re-run.

### 404/403
- unknown URL → **HTTP 404**, branded `StatusCode`, `code=404`, no overflow. `UseStatusCodePagesWithReExecute`, original status preserved. 403 branch implemented.

### Accessibility (Lighthouse)
| Page | Accessibility | Best practices | SEO | Failures |
|---|---|---|---|---|
| Admin Dashboard | **1.0** | **1.0** | **1.0** | none |
| Public Home | 0.88 | 1.0 | **1.0** | pre-existing `aria-allowed-attr`, `aria-required-children`, `heading-order`, `label-content-name-mismatch` |

Remaining public-home a11y items are pre-existing markup on hero/footer (not regressed by this work); tracked under UI-012. No new axe errors introduced; admin clean.

### Responsive / console / network
- DOM checks: `scrollWidth <= innerWidth`, no horizontal overflow at 1000px; `overflow-x` rules for `max-width:991px/575px`.
- iframe harness `evidence/responsive-harness.html` + `responsive-harness.png` (375/768/1280 frames). Frame metric readout not reliably captured in this toolset; honest note above.
- Console `level=error`: **no errors** on tested pages.
- Network: 404 completed request verified.

---

## Screenshots (real captures; this model cannot visually re-open images)

`AUDIT/evidence/`:
- `home.png`, `search.png`, `results.png`, `booking-create.png`
- `admin-dashboard.png`, `admin-bookings.png`, `admin-cancellation.png`, `notfound.png`
- `responsive-harness.png`, `responsive-harness.html`
- Lighthouse JSON/HTML (temp server paths; admin score recorded above)

Note: screenshots are **captured artifacts**; this session cannot render image input, so verification relied on **DOM/console/network/Lighthouse** measurements, not pixel inspection.

---

## Build-artifact churn

- build outputs `bin/`/`obj/` are currently **tracked** in git and dirty after builds. Proposed safe cleanup (not executed here; no destructive git on unidentified files): add `.gitignore`, `git rm -r --cached bin obj`, keep files on disk. **Not pushed.**

---

## Carry-forwards (unchanged)
- **BUG-006 / CF-001** production seed freshness — open.
- **CF-002** round-trip/multi-leg booking persistence — open (dedicated phase recommended).
- **CF-003** external test project — open.
- **CF-004** real notification delivery — open.
- Reschedule fare adjustments do not adjust SkyMiles (known limitation).
