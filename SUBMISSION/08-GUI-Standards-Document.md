# GUI Standards Document

## Design System — "Aero Luxe"
- **Palette:** premium aviation blue (`--primary`), neutral surfaces, accessible muted text.
- **Typography:** clean sans-serif; clear hierarchy (eyebrow → h1 → body → hint).
- **Components:** `.btn`, `.input`, `.field`, `.panel`, `.badge-status`, `.flight-card`, `.pax-card`, `.aside-card`.
- **Layout:** responsive two-column booking layout collapsing to single column on mobile.
- **Motion:** `.reveal` on-scroll reveal with reduced-motion fallback.

## Accessibility
- Semantic landmarks, labelled form fields, `asp-validation-for` messages.
- Colour contrast verified for primary text; muted text audited (see SUBMISSION/AUDIT notes).
- Keyboard-navigable controls; focus states preserved.

## Consistency
- All pages share the two-level header and footer from the shared layout.
- Status badges use a single colour-coded vocabulary (confirmed / blocked / cancelled / rescheduled).