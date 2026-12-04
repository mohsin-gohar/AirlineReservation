# Phase 23 — APTECH Requirements Matrix

**Branch:** `phase23-complete-remediation`
**Base:** `815a0edc46523bceb02511a8bbc58c6b59d0eaa5`

## Source of requirements
The original APTECH assignment brief is **not present** in the repository, documentation, project folders or available source attachments. Where the brief is missing, the requirement is kept **BLOCKED** and its expected behavior is not invented.

## Matrix

| ID | Requirement | Status | Evidence / Note |
|----|-------------|--------|-----------------|
| FR-01 | Guest and registered users | IMPLEMENTED | Auth + role policies; guest checkout + registered user flows |
| FR-02 | Registration fields | IMPLEMENTED | Identity registration with standard fields |
| FR-03 | Registered user acting as guest | IMPLEMENTED | Registered user can book as guest |
| FR-07 | Business/First/Club/smoking/non-smoking cabins | **BLOCKED** | Original brief missing; current model has Economy/Business only. Not invented. |
| FR-11 | Date range and round-trip interaction | **BLOCKED (partially implemented)** | Round-trip date logic exists; exact brief interaction rules missing. |
| FR-13 | Reservation and confirmation | IMPLEMENTED | Create + confirmation number + notification |
| FR-14 | Two-week blocking restriction | IMPLEMENTED | 14-day block validated server-side |
| FR-15 | Hold expiry and seat release | IMPLEMENTED | Background service + hold expiry |
| CC-01 | Exit/cancellation | IMPLEMENTED | Cancel flow + refund rules |
| CC-02 | Server-side validation | IMPLEMENTED | Fare/inventory/status revalidated server-side |
| CC-03 | Unavailable flights | IMPLEMENTED | Cancelled/departed flights rejected |
| CC-04 | Complete report, synopsis, code, documentation | IMPLEMENTED | SUBMISSION/ docs + source ZIP |

## Blocked items
- **FR-07** and **FR-11**: original specification not available. Required next action: obtain the official APTECH brief. This is a documentation/spec dependency, not code work.

## Verdict
All requirements with an available specification are implemented. FR-07/FR-11 remain BLOCKED pending the original brief.