# PHASE 09 — REPORT: Passenger Profiles and SkyMiles

**Phase:** 9 of 16
**Status:** COMPLETE

---

## Phase 9 Objectives

- Complete passenger profile fields and editing (contact, travel document, gender/age).
- Loyalty (SkyMiles) balance visibility and auditable transaction history.
- Consistent SkyMiles accrual/redemption rules across booking paths.

---

## Changes Implemented

### 1. Complete passenger profile editing

- `Models/ViewModels.cs` — `ProfileEditViewModel` now includes `Gender`, `Age` and `PreferredCreditCard`.
- `Controllers/ProfileController.cs` — GET and POST map all editable fields; credentials and SkyMiles balance are never writable from the profile form (ownership enforced by `id != model.UserId → Forbid()`).
- `Views/Profile/Edit.cshtml` — form fields added for gender, age and preferred card.

### 2. SkyMiles transaction history

- `Controllers/ProfileController.cs` — `Index` now loads the member's latest 50 `SkyMilesTransaction` records.
- `Views/Profile/Index.cshtml` — typed tuple view model `(User, List<SkyMilesTransaction>)`; new "SkyMiles activity" table shows date, reason and signed mile movement alongside the balance.

### 3. Loyalty consistency

- `Services/ReservationService.cs` — cancellation reversals are now proportional to the actual refund: 25% refund reverses 25% of earned miles (previously always reversed the full fare irrespective of refund percentage).
- Reversal creates an auditable `SkyMilesTransaction` with reason "SkyMiles reversed on cancellation"; zero-mile reversals are skipped.

### 4. Tests

- `AirlineReservation.Tests/ReservationServiceTests.cs` — added `CancelAsync_ReversesMilesInProportionToRefund` (25% refund on 500-fare booking reverses 125 miles, leaving 875).

---

## Verification

| Check | Result |
|---|---|
| `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` | ✅ 0 Warnings, 0 Errors |
| `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` | ✅ 15/15 Passed |
| New EF migration required | ❌ None (existing User columns reused) |

---

## Completion Criteria

- [x] Passenger profile fields complete and editable.
- [x] SkyMiles balance + transaction history visible to members.
- [x] Accrual/reversal rules consistent with actual refunds.

---

## Handover Notes (to Phase 10)

- Admin/clerk workflows still need full verification (Phase 10), including user management and booking oversight.
- Reschedule fare adjustments currently do not adjust SkyMiles; Phase 10/11 can decide whether loyalty accrual should follow fare differences.
- Test project remains outside the repo root; Phase 13 relocation still pending.
