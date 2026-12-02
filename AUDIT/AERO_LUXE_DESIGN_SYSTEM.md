# AERO LUXE Design System

## Color Palette

| Token | Hex | Usage |
|---|---|---|
| Warm Pearl Background | `#F5F3EE` | Page backgrounds |
| Pure White Surface | `#FFFFFF` | Card surfaces, form fields |
| Midnight Ink | `#172536` | Top utility strip, nav borders |
| Deep Ink | `#111E2B` | Admin sidebar |
| Secondary Ink | `#26384A` | Secondary backgrounds |
| Burnished Copper | `#A76D45` | Premium highlights, accent |
| Champagne Brass | `#D1B17A` | Premium accents |
| Soft Copper | `#F2E8DF` | Subtle card backgrounds |
| Warm Stone | `#EAE7E0` | Borders, dividers |
| Main Text | `#18202A` | Primary body text |
| Secondary Text | `#556273` | Secondary text, hints |
| Muted Text | `#7E8995` | Muted text, captions |
| Border | `#DEDCD5` | Form borders, dividers |

## Semantic Status Colors (separate from brand)

- **Success**: Accessible green (not from brand palette)
- **Warning**: Accessible amber (not from brand palette)
- **Danger**: Accessible red (not from brand palette)
- **Informational**: Restrained neutral/blue-gray

## Typography

### Font Families

- **Display/Headings**: `Fraunces, "Iowan Old Style", "Palatino Linotype", "Book Antiqua", Georgia, serif`
- **Body/Forms/UI**: `Plus Jakarta Sans, "Inter", system-ui, -apple-system, "Segoe UI", sans-serif`

### Type Scales

| Purpose | Font Size | Line Height | Font Weight |
|---|---|---|---|
| Page heading (H1) | clamp(2.4rem, 4.6vw, 4.2rem) | 1.08 | 800 |
| Section heading (H2) | clamp(1.5rem, 2.6vw, 2.15rem) | 1.16 | 700 |
| Section heading (H3) | 1.25rem | 1.16 | 700 |
| Body text | 1rem | 1.6 | 400 |
| Small text | .875rem | 1.4 | 500 |
| Caption/Muted | .75rem | 1.3 | 500 |
| Button text | .95rem | 1.16 | 700 |
| Caption/Eyebrow | .72rem | 1.1 | 700 |

### Letter Spacing

- Display: -.02em to -.01em
- Body: normal
- Eyebrow/uppercase: .14em

## Components

### Buttons

#### Primary Button

- Background: Midnight Ink `#172536`
- Color: White `#FFFFFF`
- Border: 1px solid transparent
- Border Radius: 12px
- Font Family: `Plus Jakarta Sans, Inter, system-ui, sans-serif`
- Font Weight: 700
- Font Size: .95rem
- Padding: 13px 26px
- Hover: Transform translateY(-2px), subtle background darken
- Active: Scale(.97)
- Transition: all .25s ease

#### Secondary Button (Ghost)

- Background: Transparent
- Color: Midnight Ink `#172536`
- Border: 1px solid `#DEDCD5` (Warm Stone/Border)
- Border Radius: 12px
- Font Family: `Plus Jakarta Sans, Inter, system-ui, sans-serif`
- Font Weight: 700
- Font Size: .95rem
- Padding: 13px 26px
- Hover: Border color `#A76D45` (Burnished Copper), background rgba(#A76D45, 0.1)
- Transition: all .25s ease

#### Secondary Action

- Background: Transparent
- Border: 1px solid `#DEDCD5` (Warm Stone)
- Color: `#556273` (Secondary Text)
- Border Radius: 12px
- Padding: 10px 20px
- Hover: Background `#F2E8DF` (Soft Copper)

### Form Labels and Fields

- Label Font Weight: 600
- Label Font Size: .82rem
- Label Color: `#556273` (Secondary Text)
- Input Background: White `#FFFFFF`
- Input Border: 1px solid `#DEDCD5` (Border)
- Input Border Radius: 12px
- Input Padding: 12px 16px
- Input Font Family: `Plus Jakarta Sans, Inter, system-ui, sans-serif`
- Input Font Size: 1rem
- Input Color: `#18202A` (Main Text)
- Input Focus Border: `#A76D45` (Burnished Copper)
- Input Focus Shadow: 0 0 0 3px rgba(#A76D45, 0.15)

### Validation Errors

- Text Color: `#B45F0A` (accessible amber, separate from brand)
- Field Border: 1px solid `#F2DCDB` (Soft Copper with error)
- Field Background: `#FEF2E9` (very light amber tint)
- Error Message Font Size: .75rem
- Error Message Font Weight: 500

### Cards

- Background: White `#FFFFFF`
- Border: 1px solid `#DEDCD5` (Border)
- Border Radius: 16px
- Box Shadow: 0 2px 10px rgba(0,0,0,.05)
- Padding: var(--s3) = 24px

### Search Filters

- Background: White `#FFFFFF`
- Border: 1px solid `#DEDCD5` (Border)
- Border Radius: 12px
- Padding: 16px

### Badges

- Background: `#F2E8DF` (Soft Copper)
- Color: `#18202A` (Main Text)
- Border Radius: 20px
- Font Size: .72rem
- Font Weight: 700
- Letter Spacing: .08em

### Modals

- Background: White `#FFFFFF`
- Border Radius: 16px
- Box Shadow: 0 8px 32px rgba(0,0,0,.15)
- Padding: 32px
- Maximum Width: 520px

### Tables

- Border Collapse: collapse
- Row Background: White `#FFFFFF`
- Alternating Row: `#F5F3EE` (Warm Pearl)
- Header Background: `#F2E8DF` (Soft Copper)
- Header Color: `#18202A` (Main Text)
- Cell Padding: 12px 16px
- Text Color: `#18202A` (Main Text)

### Empty States

- Background: `#F5F3EE` (Warm Pearl)
- Icon Color: `#556273` (Secondary Text)
- Title Color: `#18202A` (Main Text)
- Description Color: `#556273` (Secondary Text)
- Illustration Opacity: .6

### Pagination

- Link Background: White `#FFFFFF`
- Link Border: 1px solid `#DEDCD5` (Border)
- Link Color: `#556273` (Secondary Text)
- Link Border Radius: 8px
- Link Padding: 8px 12px
- Current Page: Background `#F2E8DF` (Soft Copper), Color `#18202A`
- Hover: Background `#EAE7E0` (Warm Stone)

### Dashboard Metrics (KPI Cards)

- Background: White `#FFFFFF`
- Border: 1px solid `#DEDCD5` (Border)
- Border Radius: 16px
- Padding: 24px
- Icon Background: `#F2E8DF` (Soft Copper)
- Icon Color: `#A76D45` (Burnished Copper)
- Title Color: `#556273` (Secondary Text)
- Value Color: `#18202A` (Main Text)

### Alerts and Notifications

- Background: `#F5F3EE` (Warm Pearl)
- Border: 1px solid `#DEDCD5` (Border)
- Close Button: `#7E8995` (Muted Text)
- Icon: `#A76D45` (Burnished Copper) for warnings, `#172536` (Midnight Ink) for info

### Responsive Navigation

#### Desktop

- Top utility strip: Midnight Ink `#172536`
- Primary navigation links: `#556273` (Secondary Text), active: `#18202A` (Main Text)
- Brand: `#18202A` (Main Text)
- Search CTA: Primary button Midnight Ink with white text

#### Mobile

- Collapsible drawer background: White `#FFFFFF`
- Drawer links: `#18202A` (Main Text)
- Drawer divider: `#DEDCD5` (Border)
- Menu toggle: `#172536` (Midnight Ink)

### Page Headings and Breadcrumbs

- Heading Font Family: `Fraunces, "Iowan Old Style", serif`
- Heading Color: `#18202A` (Main Text)
- Breadcrumb Separator: `/` in `#556273` (Secondary Text)
- Breadcrumb Link Color: `#556273`
- Breadcrumb Active Color: `#18202A`

### Footer

- Background: `#111E2B` (Deep Ink)
- Footer Text: `#B9C5D8` (Light neutral)
- Footer Link: `#D1B17A` (Champagne Brass)
- Footer Brand: `#FFFFFF` (White)
- Footer Sub: `#D1B17A` (Champagne Brass)

## Design Rules

- **No excessive gradients**: Use subtle single-color backgrounds or very restrained gradient accents only
- **No neon colors**: All colors must be muted and sophisticated
- **No bright electric-blue buttons**: Primary actions use Midnight Ink
- **No excessive glassmorphism**: Use frosted sparingly, never as default
- **No huge rounded cards**: Border radius max 16px
- **No random decorative circles**: All decorative elements must have purpose
- **No overused gold**: Burnished Copper used as accent only
- **Consistent shadows**: Single shadow palette, no random shadow variations
- **Respect prefers-reduced-motion**: All animations must respect user preferences
- **WCAG 2.2 AA contrast**: Minimum 4.5:1 for normal text, 3:1 for large text

## Implementation Notes

- All CSS variables defined in `:root` selector in `base.css`
- Components built on existing Bootstrap 5 foundation
- Design tokens used via CSS `var()` functions
- No inline styles in new code (use CSS classes or CSS variables)
- All existing MVC form names and model bindings preserved
- No breaking changes to existing functionality
- Accessibility-first approach throughout

## Browser Support

- Chrome 100+
- Firefox 100+
- Safari 15+
- Edge 100+
- Mobile browsers iOS 15+, Android 10+

## Responsive Breakpoints

- Mobile: 360px, 390px
- Tablet: 768px, 1024px
- Laptop: 1280px
- Desktop: 1440px
