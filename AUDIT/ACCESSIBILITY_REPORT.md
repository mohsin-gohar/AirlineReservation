# Accessibility Report — Phase 12 Redesign

**Target:** WCAG 2.2 AA. **Date:** 2026-12-02.  
**Verification:** Lighthouse + DOM + keyboard + inspection. **No axe full sweep; no real screen-reader; no viewport emulation; no pixel inspection.** Honest residuals below.

## What this redesign added
- `aviation.css` `:focus-visible`, contrast tokens (text `#111827/#475569`, muted `#94A3B8`, border `#CBD5E1`, `#228B4A` accent, `#172554` CTA). 
- Kept semantic `<main>`, `<nav>`, `<header>`, `<footer>`, skip-link. 
- `role="tablist"` + **`role="tab"`** + `aria-selected` (fixed UI-012 `aria-required-children`/`aria-allowed-attr` on trip tabs). 
- `aria-*` on admin sidebar; `<main tabindex="-1">`; `adminScrim`. 
- **Removed `onsubmit="return confirm()"`** → shared `#confirmModal` + `data-confirm`. 
- `aria-live`, reduced-motion. 
- Demo creds not shown in production. 
- Brand `aria-label` mismatch reduced. Footer `h6`→`h5`. 
- Meta description. 

## Lighthouse (actual runs)
| Page | Accessibility | Best practices | SEO | Residual |
|---|---|---|---|---|
| Home `/` | 0.95 | 1.0 | 1.0 | `color-contrast`, `heading-order` |
| Admin `/Admin` | 0.95 | 1.0 | 1.0 | `color-contrast` |

## Keyboard (observed)
- Admin: open→`aria-expanded`, focus→first panel link, Tab trap, **Escape**→close + restore + `aria-expanded=false`. 
- Public nav mobile + Escape + restore (Phase 12). 
- `data-confirm` modal Cancel/Yes + `data-bs-dismiss`. 
- Submit guard doesn't remove antiforgery; disables after click. 

## Remaining (UI-012, not closed)
- Residual **color-contrast** on specific public/admin labels (not fully pinned; admin improved `.admin-nav .group`, `.kpi small`, `.hint`). 
- **heading-order** on homepage footer/sections. 
- Not full axe + screen-reader + real keyboard on every page. 
- Not verified at all viewport sizes. 

CF-003 etc unaffected. **No claim WCAG AA complete.**


## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.

