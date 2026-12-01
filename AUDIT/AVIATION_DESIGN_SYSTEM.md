# Premium Editorial Aviation — Design System

**Phase:** 12 visual redesign (workstream: global design system)  
**Source of truth:** `wwwroot/css/aviation.css`, loaded **last** after existing CSS in `Views/Shared/_Layout.cshtml` and `Areas/Admin/Views/Shared/_AdminLayout.cshtml`. No markup/routing/business-logic change.

> Inspired by the *reference* website's **design philosophy** (editorial spacing, elegant serif + clean sans, restrained palette, premium cards, clear hierarchy, calm dashboards). **Not** its branding, text, logos, or images. No dental/health claims. Original premium **aviation** identity.

## Concept
**Premium Editorial Aviation / Modern Boutique Airline.** Trust, luxury, comfort, simplicity, professionalism, travel excitement, clear booking information. Restrained: no excessive gradients, no glassmorphism, no oversized rounded cards, no random decoration.

## Color tokens (CSS variables; overrides existing `base.css`)
```
/* surfaces */ --bg:#FAFAF5; --sky-50:#F4F2EC; --sky-100:#F1F5F9; --card:#FFFFFF;
--line:#CBD5E1; --line-strong:#CBD5E1;
/* text */ --ink-900:#111827; --ink-700:#475569; --ink-500:#475569; --ink-400:#94A3B8;
/* brand */ --navy-950:#113825 (forest); --navy-800:#1a4a32; --navy-700:#228B4A (primary green); --navy-600:#228B4A;
--blue-600:#172554 (primary button); --blue-500:#172554; --gold:#A8844E; --gold-soft:#F3ECDC;
/* CTA */ --btn-primary:#172554; --grad-primary:#172554; --grad-hero:forest gradient;
```
Palette matches requested: bg `#FAFAF5`, alt `#F4F2EC`, forest `#113825`, primary green `#228B4A`, primary button `#172554`, text `#111827`, secondary `#475569`, muted `#94A3B8`, border `#CBD5E1`, soft `#F1F5F9`, card `#FFFFFF`, muted champagne/brass `--gold` used sparingly (Business/premium accent).

## Typography
- **Display:** `--font-display: "Fraunces", "Iowan Old Style","Palatino Linotype","Book Antiqua",Georgia,serif`. Large editorial `h1/h2`, brand. 
- **Body/UI/forms/dashboard:** `--font-body:"Inter",system-ui,-apple-system,"Segoe UI",sans-serif`.
- Local Google-font preconnect retained; **sensible serif/sans fallbacks**. No external font requirement for layout.
- Consistent `h1..h4` hierarchy; line-height; `.eyebrow` 0.72rem/0.18em. 

## Spacing / shape / shadow
- Spacing scale `--s1..--s12` (8px base) retained. 
- Radius `--r-sm:8 --r-md:10 --r-lg:12 --r-xl:14`; buttons 10px; cards 14px.
- Shadows `--shadow-xs/sm/md/lg` subtle; `--shadow-sm` cards, `--shadow-md` search, `--shadow-lg` hero visual.
- Transitions ~150–250ms; `prefers-reduced-motion` honored. No heavy animation.

## Buttons (`.btn`)
`btn-primary` `#172554`; `btn-ghost`; `btn-light`; `btn-sm`; disabled/`is-loading`; `:hover` subtle `translateY(-1px)` + shadow; `:focus-visible`. 

## Forms
`.input/.field` rounded 10px, `#CBD5E1`, focus `#228B4A` ring; `label` 600/.82rem; `.field-error`/`.text-danger` `#b91c1c`; validation summary. Existing model binding + antiforgery + `data-*` hooks preserved.

## Cards
`.panel/.aside-card/.auth-card/.empty-state/.kpi/.chart-card/.admin-panel/.flight-card/.dest-card/.ticket-card/.alt-option` → `#FFF`, `1px #CBD5E1`, radius 14, `--shadow-sm`. `.flight-card:hover` lift. 

## Header (public, two-level)
- `.av-top-strip` `#113825`, "Booking management · Flight information · Customer support" + real links (Flight Status / Booking.Status / Home.Contact). **No invented contact numbers, announcements, or airline partnerships.** Hidden on `max-width:991px`.
- `.site-nav` sticky; `backdrop-filter`; `#FAFAF5`; `1px #CBD5E1`. `.nav-link` active `#EAF4EE` + underline; hover `#F1F5F9`. Brand + `.brand-name` serif. Sign in / Account / prominent CTA. Mobile `.nav-toggle` keyboard (existing site.js), Escape + restore. `nav-overlay` removed on home so light hero readable. 

## Admin
`.admin-sidebar` `#113825`; `.admin-topbar` sticky blur; `body.admin-body` `#FAFAF5`; `.kpi/.data-table/.admin-panel`. Sidebar nav `#d8e6da`. `aria-expanded/controls`, skip link, `<main tabindex="-1">`, focus trap, Escape, scrim, `admin-nav-open`. Responsive `overflow-x`. `aviation.css` loaded last in admin. Preserve role restrictions server-side.

## Focus / a11y
`:focus-visible` 2px `#228B4A`; semantic `<main>`, `<nav>`, skip-link; `role=tablist/tab`, `aria-selected`; reduced-motion. 

## Images
Local `wwwroot/images/aviation-hero.jpg` (downloaded properly-licensed Unsplash aviation; **not** a hotlink; no branding). CSS `background` + `linear-gradient` fallbacks. **Image generation tool unavailable (insufficient balance)** — no AI-generated photography claim. Pre-existing Unsplash backgrounds remain where already present; not verified pixel-quality in this model. No fabricated logos/partnerships.

## Documented limitation
This model **cannot render image input**; design verified via DOM + Lighthouse + screenshots-as-artifacts, **not** pixel inspection. Viewport emulation unavailable; responsive via CSS + overflow checks + iframe harness.
