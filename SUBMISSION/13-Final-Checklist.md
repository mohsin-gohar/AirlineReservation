# Final Checklist

> **HISTORICAL** — the 36/36 test reference is a Phase 13 snapshot. Current count is 74 (see `18-Test-Evidence.md`).

## Mandatory (executed in this environment)
- [x] Baseline verified (branch, HEAD `c2b7d0a`, clean tree).
- [x] Work on new branch `submission/aptech-compliance-final`.
- [x] .NET 8 MVC + Razor + EF Core + SQL Server preserved.
- [x] Round-trip refund double-count fixed (percentage of actual charge).
- [x] SkyMiles reversed proportionally to actual refund.
- [x] Whole-itinerary blocked-hold expiry (grouped by ItineraryId).
- [x] Whole-itinerary confirmation & cancellation (already grouped; verified).
- [x] Registration fields (id, name, password, address, phone, email, gender, age, preferred payment) + SkyMiles=0 + masked payment.
- [x] Search: single-date boundary, inclusive range end, stopover city name, serviced = scheduled/future, duplicate city names allowed.
- [x] Reschedule rejects blocked bookings.
- [x] SMTP email adapter + clearly-marked preview/log adapter (never claims real delivery).
- [x] **Connecting / multi-leg booking** with normalized persisted `ItineraryLeg` rows (reserve all legs, combined fare, one reference, cancel all together).
- [x] Security headers (nosniff, X-Frame-Options, Referrer-Policy, Permissions-Policy, HSTS over HTTPS).
- [x] EF migrations (CityName index + seed scenarios + ItineraryLeg table).
- [x] 36/36 unit tests pass; build 0 warnings / 0 errors.
- [x] SUBMISSION docs (20) created.
- [x] README Windows setup.
- [x] Committed locally on compliance branch (not pushed).

## Not executed (environment limits — honest status)
- [ ] SQL Server migration on a clean isolated DB (no SQL Server instance available here).
- [ ] CI / PR run (no push/remote permitted).
- [ ] Real SMTP delivery (no SMTP credentials).
- [ ] Real-device responsive / browser-console E2E (no browser automation here).
- [ ] First/Club/smoking cabin inventory (current inventory is Economy/Business; assignment's extended classes are documented as a known gap).
- [ ] Round-trip **rescheduling both directions** (single-booking reschedule works; full round-trip two-direction reschedule is not implemented).

## Verdict
Conditionally ready for academic submission: all executed mandatory checks pass; the items above are explicitly unverified or scoped out and must not be claimed as passed.