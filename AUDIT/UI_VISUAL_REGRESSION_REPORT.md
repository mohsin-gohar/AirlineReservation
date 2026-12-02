# UI Visual Regression Report — Phase 12 Redesign

**Date:** 2026-12-02  
**Method:** static diff + in-app browser smoke + DOM metrics + Lighthouse + screenshots. **Not** pixel-diff (no baseline images, no viewport emulation, no image input).

## Regression checks
| Check | Result |
|---|---|
| `aviation.css` loads after all CSS (public + admin) | observed `styleSheets` includes `aviation.css` |
| No CSS variables removed; only overridden + added | `aviation.css` appends `:root` + classes |
| Razor partials/layouts retained; no route/controller renames | `_Layout`, `_AdminLayout`, `_FlightCard`, `StatusCode`, etc. intact |
| Model binding / antiforgery / `data-*` preserved | `asp-for`, `name=Item1.*` + `item1`, `data-confirm`, `data-skeleton`, `data-admin-menu`; build green; 16/16 |
| Business logic unchanged | no controller financial edits in this workstream; no SQL changes; `TreatWarningsAsErrors` green |
| No horizontal overflow | `scrollWidth ≤ innerWidth` on tested pages |
| No console errors | `level=error` empty |
| No fake data introduced | removed fabricated **hero-stats**; no new invented routes/prices/partnerships; footer trust removal of `IATA/PCI-DSS/ISO` badges; no `4.9` hero (pre-existing `trust-strip` `4.9` not re-verified) |
| Reduced motion | `@media (prefers-reduced-motion:reduce)` |
| Focus visible | `:focus-visible` |
| Admin auth unchanged | `AdminAuthorize`; UI hiding not security |
| No push | local only |

## Pages visually smoke-tested (screenshots + DOM)
home, Flight/Search, Flight/Results, Account/Login, Admin `/Admin`, plus Phase 12 booking/admin evidence retained. Saved `AUDIT/evidence/ui-redesign/`.

## Findings not fixed (honest)
- Residual **color-contrast** + **heading-order** (UI-012). 
- Pre-existing external Unsplash backgrounds in non-hero sections (not all localized; hero localized). 
- Cannot pixel-verify all 6 viewport sizes. 
- Pre-existing wording/offers/trust-strip content not exhaustively re-audited. 

## Regression risk
- `aviation.css` `:root` overrides `--ink-*`,`--navy-*`,`--blue-*`,`--grad-primary`,`--font-display`. Components relying on `--navy-950` dark will become forest `#113825`. Build + smoke green; **visual full sweep not done**. 

Carry-forwards unaffected.


## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.

