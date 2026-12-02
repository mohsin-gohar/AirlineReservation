# Login UI Bug Fix — `/Account/Login`

**Branch:** `fix/login-ui`  
**No backend/auth/route/model change.** No form-name/antiforgery change. Palette (Aero Luxe/Phase 13) preserved. 

## Honest input limitation
This model **cannot render image input**; it could not inspect the attached screenshot pixels. Reproduced locally `/Account/Login`; verified via **DOM/console/Lighthouse-class checks + screenshots-as-artifacts**, not pixel comparison. **No viewport emulation** in toolset; used responsive `@media` + iframe harness. 

## Root causes & fixes
1. **Form/card invisible/missing** — `.auth-card` had no own surface; relied on nested `.panel`, could overflow/collapse; reveal. **`.auth-card` full visible `#FFF`, `max-width`, `min-width:0`, `overflow:visible`, z-index, padding.** 
2. **Compressed left panel** — `.auth-wrap` `1.05fr 1fr` + `min-height:100vh` + `auth-side min-height` issues. **balanced `1.05fr 1fr`, `isolation`, `stretch`, `min-height:0`, no fixed height.** 
3. **Hero image/branding/quote sizing** — `.auth-side .bg` `inset`, `cover`, `center`, `no-repeat`, `opacity`, `::after` overlay `z`. **`.auth-quote z2`, `max-width`, `clamp`, `text-wrap`, brand `z2`.** 
4. **Readable typography/controls** — `clamp`, `line-height`, `.input width:100%;max-width`, `box-sizing`, `label`, no excessive sizes. 
5. **Footer after content, no blank below** — `.auth-wrap min-height:calc(100vh - nav-h)` not `100vh` + footer; **`.site-footer{margin-top:0}`, no footer `::before/::after`, no `main` min-height.** 
6. **Black curved bottom artifact** — `#skeletonOverlay` was **not styled** (`display:none`) and always rendered static at page bottom; `.skeleton`/`.sk-*`. **`#skeletonOverlay{position:fixed;inset:0;z-index;display:none;...}` `.on{display:flex}`.** 
7. **No overflow / fixed heights** — `overflow-x:clip`, `overflow` on wrap; `max-height:none`; responsive `@media`. 
8. **Checked `.auth-wrap`, `.auth-side`, `.auth-main`, `.auth-card`, `.reveal`, `aviation.css`, `account.css`, `_Layout`.** 
9. **JS reveal not hiding content** — `.reveal` already `opacity:1`; `site.js` only adds `.in`; added `.auth-wrap .reveal{opacity:1!important;transform:none!important;visibility:visible}`. Content stays if JS fails. 
10. **Responsive** `@media max-width:900px`, `480px`. Sizes 1440/1366/1024/768/390/360. **Not pixel-verified real-device.** `responsive-login-harness.html`. 

## Files changed
- `wwwroot/css/account.css` (auth split restyle + responsive + reveal + panel + inputs)
- `wwwroot/css/aviation.css` (`#skeletonOverlay`, footer no blank, `site-footer::before/after none`)
- `Views/Account/Login.cshtml` (remove inline styles, readable password placeholder; **no form/name/token change**)
- `AUDIT/evidence/login-ui-fix/login-before.png`, `login-after.png`, `responsive-login-harness.*`

## Preserved
`asp-action=Login`, `method=post`, `email`, `password`, `name`, `required`, `autocomplete`, `__RequestVerificationToken`, `asp-validation-summary`, Development-only demo hint, brand, quote, image, no backend change. `CF-002` etc unaffected. 

## Tests
`dotnet build AirlineReservation.sln --no-restore --nologo` **0/0**; `dotnet test ... --no-build` **19/19**. Not pushed/deployed.
