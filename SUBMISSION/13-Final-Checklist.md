# Final Checklist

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
- [x] EF migration for schema changes (CityName index + seed scenarios).
- [x] 33/33 unit tests pass; build 0 warnings / 0 errors.
- [x] SUBMISSION docs (20) created.
- [x] README Windows setup.
- [x] Committed locally on compliance branch (not pushed).

## Not executed (environment limits — honest status)
- [ ] SQL Server migration on a clean isolated DB (no SQL Server instance available here).
- [ ] CI / PR run (no push/remote permitted).
- [ ] Real SMTP delivery (no SMTP credentials).
- [ ] Real-device responsive / browser-console E2E (no browser automation here).
- [ ] Connecting multi-leg **booking** normalisation into persisted legs (search returns connecting itineraries; the booking path still books the first leg — see limitations).
- [ ] First/Club/smoking cabin inventory (current inventory is Economy/Business; assignment's extended classes are documented as a known gap).

## Verdict
Conditionally ready for academic submission: all executed mandatory checks pass; the items above are explicitly unverified or scoped out and must not be claimed as passed.