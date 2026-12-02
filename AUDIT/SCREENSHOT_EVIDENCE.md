# Screenshot Evidence — Phase 12 Redesign

**Date:** 2026-12-02  
**Environment:** in-app Chromium; Development; EF Core InMemory; sandbox; `http://localhost:5180`.  
**Capture:** real `browser.screenshot` PNG `fullPage`. 

**Honest limitation:** this model **cannot render image input** (“Cannot read screenshot.png (this model does not support image input)”). Screenshots are **captured artifacts**; verification relied on DOM/console/network/Lighthouse, not pixel inspection. **No viewport emulation** in this toolset; sizes 1440/1280/1024/768/390/360 **not** pixel-verified. 

## Redesign screenshots (`AUDIT/evidence/ui-redesign/`)
| File | Page | Notes |
|---|---|---|
| `home.png` | `/` | hero-editorial + local image + search + top strip |
| `search.png` | `/Flight/Search` | restyled |
| `login.png` | `/Account/Login` | restyled; no prod demo creds |
| `admin-dashboard.png` | `/Admin` | restyled admin |

## Phase 12 booking/admin evidence (retained, `AUDIT/evidence/`)
`home.png`, `search.png`, `results.png`, `booking-create.png`, `admin-*.png`, `notfound.png`, `responsive-harness.*`. 

## Iframe responsive harness
`AUDIT/evidence/responsive-harness.html` + `responsive-harness.png` (375/768/1280 frames). Frame metric readout not reliably captured; honest note. 

## Not captured
- Real-device screenshots. 
- Full E2E screenshots. 
- Pixel-diff baselines. 
- Real SQL Server runs. 

## Build/test artifacts
Build **0/0**; tests **16/16**. Lighthouse scores in `AUDIT/ACCESSIBILITY_REPORT.md`.


## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.

