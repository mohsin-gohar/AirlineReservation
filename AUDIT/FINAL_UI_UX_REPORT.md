# Airline Reservation System — Final UI/UX Report

**Visual Identity:** SkyPulse / Aero Luxe Design System  
**Frameworks:** Razor Views, Bootstrap 5, Custom CSS Tokens, Vanilla JavaScript  

---

## 1. Responsive Layout Verification
All core customer and admin pages were rendered and inspected via Playwright across 7 viewport widths:
- **360px & 390px (Mobile):** Single-column cards, collapsible mobile hamburger drawer, responsive seat picker map with horizontal scroll container, stackable fare breakdown.
- **768px & 1024px (Tablet):** Multi-column grid adapts smoothly, sticky sidebars convert to inline sections, tables scroll horizontally inside overflow containers.
- **1280px, 1440px & 1920px (Desktop):** Full side-by-side layout, sticky booking summary aside, admin sidebar navigation.

---

## 2. Interactive Components
- **Interactive Seat Map:** Shows First/Business/Economy seats with real-time status (`seat-free`, `seat-picked`, `seat-occupied`).
- **Stepper Progress Bar:** Visual 4-step progress indicator (`Flight` → `Passenger` → `Review` → `Confirmation`).
- **Boarding Pass View:** Clean ticket card with airline branding, flight route, time, cabin, seat numbers, UTC check-in status badge, and barcode representation.
- **Toast Notifications & Modals:** Standardized alert banners and modal confirmation prompts.
