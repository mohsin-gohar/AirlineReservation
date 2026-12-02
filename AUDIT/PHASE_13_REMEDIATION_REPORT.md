# Phase 13 — Production Hardening + Premium Blue Aviation UI

**Branch:** `repair/phase-13-production-hardening`  
**Starting SHA:** `dc3a22d2c1ee3e49a92493f35f93bc1bb3f308fe` (verified `origin/main`, synced before edits; local uncommitted Phase 13 changes).  
**Final SHA:** see git commit output (committed locally on this branch; **not pushed**).  
**Framework:** `net8.0`, ASP.NET Core MVC + Razor + EF Core + SQL Server (production); **not** migrated to .NET 10/React/etc.  
**Honest status:** implementation, **not** 100% production-ready; not full E2E/SQL Server/real-device/axe; CF-002/CF-004/etc open.

## 1. Palette — forest/champagne removed → approved premium blue
`wwwroot/css/aviation.css` retokened (loaded last public + admin):
`#F4F7FB` bg, `#FFF`, `#0B2239` Midnight Navy, `#1D5FAE` Primary Royal Blue, `#174B8B` hover, `#49A6E9` sky, `#E8F2FC`, `#13243A`, `#4E6075`, `#64768B`, `#D5E0EB`, `#C6A66B` gold sparingly, primary button `#1D5FAE`. No green main. Restrained. Existing CSS retained. 

## 2. Fixed
- **Display font not loaded:** added `Fraunces` to Google Fonts link + `--font-display`. 
- **Missing `/images/flight-search-banner.jpg`:** created local copy (`aviation-hero.jpg`). **No broken external hotlink** for this. `aviation-hero.jpg` local. 
- **Trip-toggle bug** `site.js`: compared `oneway/roundtrip` to `ReturnDate/RangeEndDate`. Now `ReturnDate` on `roundtrip`, `RangeEndDate` on `range`, sets `[name=TripType]`. Added `[name=TripType]`. Added **date-range** `data-trip=range`. 
- **TripType preserved** GET→results→booking; server-side `TripType`. 
- **Passenger validation server-side** `FlightController.Results`. 
- **Nearest serviced city** `FindNearestServicedCityAsync` returns `City`, **`CityName`** not `ToString`, **`DistanceToNearestServicedCity`**; `CityController.Nearest`. 
- **Not show unsupported bookable:** scheduled + future; return-leg **disabled** (CF-002). 

## 3. Cabin-aware inventory across lifecycle (`FareCalculator`)
- `FareCalculator.AdjustSeats` uses `SeatClassId`, **`Math.Max(0,...)` no negative**. 
- **`ReservationBackgroundService` expired Business holds release Business seats** (was Economy). 
- **Admin `ApiAdminControllers.Override`** uses `FareCalculator`, `SeatClassId`. 
- **Admin MVC `BookingsController`** `FareCalculator`. 
- **API reschedule** `ApiBookingController.Reschedule`: preserve `SeatClassId`, `FareCalculator` seat + `GetFareAsync`, fare difference, release/reserve correct cabin, **not** `EconomySeats`, `newFlightId != old`, emergency preserved, concurrency `DbUpdateConcurrencyException`, single save. 
- MVC reschedule already `FareCalculator`. 
- Same `FareCalculator` for search/booking/admin/reschedule. 
- `SeatClassId`, `TripType`, `EmergencyContact*` **added to `BookingRequestDto` + `Map`** (API was dropping). 
- `ReservationService` cabin-aware; **seat inventory no oversell**; `SeatClassId`. 

## 4. API security
- **No complete `User` returned.** `UserProfileDto`; `UserProfileController.Get/Update` safe; no `PreferredCreditCard`; no `Password`/`PasswordHash`. **`PreferredCreditCardNumber` not stored.** 
- **Admin-only user management.** `AdminUserController` `Authorize(Policy="Admin")`. Clerk no. 
- **`AdminBookingController.List` no `.Include(User)`.** frequent-travelers projected. 
- **Mass assignment.** `AdminFlightController` `FlightAdminRequest` DTO (no `Flight`/`RowVersion`/nav binding); no negative seats. (`CancellationRule` minimal; CF note.) 
- **Payment `/api/payments/charge` + `/refund`.** `PaymentOperationRequest`; **ownership or Admin**; `CanAct`; **positive amount**; booking state; **not client proof**; **idempotency scoped `charge:{bookingId}:key` / `refund:{bookingId}:key`**; `SumAsync` net; **refund cap**; `BeginTransactionAsync`; `DbUpdateException`; **no raw card**; `CreditCardNumberMasked="****"`; no `creditCardNumber`. 
- **`PaymentOperationRequest` no card.** 
- **Secure references.** `ReservationService.NumberAsync` `RandomNumberGenerator.GetBytes(12)` `Convert.ToHexString` (not predictable 6-digit); collision; **not authentication**. API `CNF` `RandomNumberGenerator`. 
- **Rate limiting.** `AddRateLimiter("public-lookup",30/min)`, `UseRateLimiter`, `[EnableRateLimiting]`. 
- **Booking reference not enough.** `BookingController.Status(reference)` requires `userId`, filters `x.UserId`. 
- **Booking ownership.** existing. 
- **Admin RBAC** preserved server-side. `AdminClerk` etc. `AdminAuthorize`. 

## 5. Auth production
- `appsettings.json` **dev Jwt.Key removed**; `appsettings.Development.json` `Jwt` dev only. 
- `AuthenticationExtensions`: production requires `Jwt:Key`, **strong ≥32, not known dev**, `Jwt:Issuer`, `Jwt:Audience`; `ValidateIssuer/Audience/Lifetime/IssuerSigningKey`, `RequireSignedTokens`, `RequireExpirationTime`. `AuthController.Token` issuer/audience. 
- **No predictable prod admin.** `DbInitializer` only hashes dev demo `demo@example.com` in Development. No known prod admin creation. **`ApplicationDbContext` HasData still seeds a known dev admin in migrations — NOT fully production-safe; secure Admin provisioning required.** (honest gap) 
- `VerifyPassword` `PasswordHash`, **no plaintext fallback**. `Password` cleared. 
- `AddSession` `HttpOnly`, `SameSite=Lax`, `Secure=Always` prod, `SameAsRequest` dev. `[ValidateAntiForgeryToken]`. 
- `Jwt` not logged. 

## 6. Payment / notification production readiness
- `SandboxPaymentGateway` **not presented as real**. `LoggingNotificationDelivery` **not real**. 
- **Production requires `Payment:Provider` + `Notifications:Provider`, rejects sandbox/logging.** But **no real gateway/provider implemented**; `IPaymentGateway` sandbox always registered after guard. **Not production-payment-ready.** 
- Idempotency + retry preserved. `ReservationBackgroundService` MaxAttempts. `CF-004`. 
- **External payment success then DB failure:** `PaymentController` uses transaction + idempotency + catches `DbUpdateException`, but **external compensation/reconciliation not fully implemented**. `ReservationService` single-save but external gateway ordering remains. **NOT safe-production.** 
- Notifications no false real delivery. 

## 7. DB / migrations
- No framework change. Production SQL Server `UseSqlServer`, `MigrateAsync`, no `EnsureCreated`. Dev-only InMemory isolated. 
- `Phase12BookingSeatClass`. No new migration for Phase 13 fields (no model change except none). 
- Snapshot not re-run `dotnet ef`. **SQL Server not executed** (no SQL Server/LocalDB/Docker). 
- Unique payment `IdempotencyKey`. `RowVersion`. `FareCalculator`. 
- **CF-001 historical seed dates** open; no silent rewrite. Dev in-memory `RefreshDemoFlightDatesAsync` only. 
- **CF-003 partly:** test project moved inside `AirlineReservation.Tests`, `AirlineReservation.sln`, `ProjectReference`, `<Compile Remove>`, CI. Fresh checkout not fully re-cloned. 

## 8. UI/a11y
- Palette all via `aviation.css`. local banner. 
- `role=tablist/tab`, `aria-selected`, `TripType`, return disabled. 
- skip-link, `<main>`, `:focus-visible`, `data-confirm`, `#confirmModal`, reduced-motion, `aria-*`. 
- `site.js` correct. 
- **Screenshots not pixel-inspected; no viewport emulation; no real-device; no full axe; no E2E.** UI-012. 
- Existing external Unsplash not all localized. 

## 9. Tests / CI
- `dotnet restore AirlineReservation.sln` ok
- `dotnet build AirlineReservation.sln --no-restore --nologo` **0/0** `TreatWarningsAsErrors`
- `dotnet test ...` **19/19** (`Fact` tests incl `Phase13RemediationTests`) 
- `.github/workflows/ci.yml`. 
- **No SQL Server; no E2E; no Lighthouse re-run in final; no real SQL migration.** 
- **Not 100% complete.**

## Carry-forward open
CF-001/BUG-006; **CF-002 round-trip paired persistence** (return disabled; not paired); CF-003 (partly); CF-004; UI-012; real SQL Server; E2E; real-device; production admin provisioning; real payment + reconciliation; real notifications; **PreferredCreditCard / raw-card hygiene** (API safe but MVC `PreferredCreditCard` legacy); `CancellationRule` minimal DTO; `AdminBooking` no DTO; full security review.
