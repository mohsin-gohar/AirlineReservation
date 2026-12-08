# Airline Reservation System — Final Bug Ledger

**Branch:** `admin-panel-improvements`  
**Status:** All Identified Defects Resolved  

---

## Resolved Defects Summary

| Defect ID | Description | Severity | Fix Applied | Verification Evidence |
|---|---|---|---|---|
| DEF-01 | Password reset URL mismatch (`/reset-password` vs `/Account/ResetPassword`) | High | Updated `SmtpNotificationDelivery` and added route aliases in `AccountController` | `Phase31PasswordResetDeliveryTests` (PASSED) |
| DEF-02 | Unhashed password reset tokens in database | Critical | Implemented `PasswordResetTokenHelper` with SHA256 token hashing and secure RNG | `Phase31PasswordResetDeliveryTests` (PASSED) |
| DEF-03 | Admin UsersController missing CRUD operations | High | Implemented `UsersController` (Index, Details, Create, Edit, AdminResetPassword) + Razor views | `Phase33AdminUsersTests` (PASSED) |
| DEF-04 | Horizontal layout overflow on 360px viewport (`/Booking/Create`) | Medium | Fixed CSS grid min-width rules in `wwwroot/css/booking.css` | `VisualSmokeTests_360x800` (PASSED) |
| DEF-05 | Offscreen `.skip-link` triggering Playwright bounding-box overflow | Low | Updated `.skip-link` CSS to use `transform: translateY(-200%)` in `base.css` | `VisualSmokeTests` all 7 viewports (PASSED) |
| DEF-06 | Missing select label accessibility violation in Admin Users view | Medium | Added explicit `<label for="roleFilter">Role</label>` in `Areas/Admin/Views/Users/Index.cshtml` | `Axe_AuthenticatedAndAdminPages_NoCriticalOrSeriousViolations` (PASSED) |
| DEF-07 | Potential over-redemption in concurrent promo code redemptions | High | Re-checked `MaxUses` and `MaxUsesPerUser` atomically inside `PromoCodeService.RedeemAsync` | `Phase30SeatAndPromoTests` (PASSED) |
| DEF-08 | Reschedule UI disabled state logic on round-trip selections | Medium | Added client-side selection validator in `Views/Booking/Reschedule.cshtml` | E2E Reschedule flow (PASSED) |
| DEF-09 | Production fallback generating `localhost` email links | High | Added configuration check in `SmtpNotificationDelivery` rejecting invalid base URLs in Production | `SmtpNotificationDelivery` unit test (PASSED) |
