# Phase 26 — Repository Inventory

**Branch:** `phase26-final-remediation`
**Base (verified):** `ccf91dda927d363da24f8c0e041d3d5d1bfed3b9`
**Date:** 2026-12-05

## Method
`git ls-files` inventory; first-party logic inspected; vendor (`wwwroot/lib/**`), `bin/`, `obj/`, binaries excluded. Marker scan (TODO/FIXME/HACK/NotImplementedException) → **0 found**.

## Ledger (abridged by area)

| Area | Files | Inspected | Status | Finding | Action |
|------|-------|-----------|--------|---------|--------|
| Root config | Program.cs, appsettings*.json, csproj | Yes | Fixed | Forwarded headers absent | Added trusted-proxy config |
| Controllers | Account/Booking/Flight/Home/Newsletter/Profile | Yes | OK | — | — |
| API controllers | ApiControllers, ApiBookingControllers | Yes | Fixed | Raw City/ Booking entities | DTO projections |
| Admin controllers | Areas/Admin/Controllers/* (9) | Yes | OK | Phase 25 fixed leaks | Payment-ops endpoints added |
| Services | Reservation/FlightSearch/FareCalculator/PaymentReconciliation/Sandbox/Smtp/Logging/Background/DbInit/PaymentMask | Yes | Fixed | Worker non-atomic; delivery result ignored | Durable claims; honour result |
| Models | Entities/Itineraries/LifecycleOperation/PaymentOperation/ViewModels | Yes | Fixed | No hold-release marker | Added HoldReleasedAt |
| DTOs | ApiDtos | Yes | Fixed | Missing City/SkyMiles DTOs | Added |
| Data | DbContext, DesignTimeFactory | Yes | OK | — | Migration added |
| Migrations | 22 files incl. Phase26HoldReleaseClaim | Yes | OK (not run on SQL Server) | — | Snapshot clean |
| Views | 40+ | Yes | OK | — | — |
| JS/CSS | site.js, base/navbar/home/motion/admin… | Yes | Fixed | Phase 25 nav fixes retained | — |
| Tests | 12 xUnit files | Yes | OK | 101 passing | — |
| CI | .github/workflows/ci.yml | Yes | OK | — | — |
| Docs/ZIP | README, AUDIT, SUBMISSION, ZIP | Yes | OK | — | Regenerated |

## Defects found & fixed this phase
1. Production notification validation accepted arbitrary provider then fell back to logging — fixed.
2. Reconciliation matched on idempotency key alone — fixed (booking/amount/type + duplicates).
3. Background worker used no durable claim — fixed (atomic conditional UPDATE).
4. Worker marked notification Sent even when transport reported failure — fixed.
5. Raw City/Booking/SkyMiles API entities — fixed with DTOs.
6. No trusted-proxy forwarded headers — added (opt-in).
7. No durable hold-release marker — added `HoldReleasedAt` + migration.