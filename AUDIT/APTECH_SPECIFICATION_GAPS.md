# APTECH Specification Gaps

**Branch:** `phase24-same-day-final-closure`
**Date:** 2026-12-05

## Search performed
Searched the repository, documentation, workspace and available attachments for the original APTECH assignment brief. Searched for: "FR-07", "FR-11", "smoking", "Club class", "First class", "brief", "assignment", "specification".

## Result
The official APTECH brief is **NOT present** in the repository or the available workspace. No file contains the authoritative wording for FR-07 (cabin classes) or FR-11 (date range / round-trip interaction).

## FR-07 — BLOCKED
- Current implementation: Economy and Business cabins only, with inventory, fares, validation, persistence, cancellation and rescheduling support.
- Missing: official specification for First, Club, smoking and non-smoking cabin combinations.
- Required next action: obtain the official APTECH brief or instructor confirmation answering:
  1. Which cabin classes are required (First, Club, Business, Economy)?
  2. Are smoking/non-smoking distinctions required, and how do they map to inventory?
  3. What fare rules apply per cabin?
  4. Are there cabin-specific passenger constraints?

## FR-11 — BLOCKED (partially implemented)
- Current implementation: round-trip date validation, return-after-arrival check (overnight-aware), return-date exact match, reverse route, same-flight rejection.
- Missing: exact date-range and round-trip interaction rules from the brief.
- Required next action: obtain the official brief to confirm the exact interaction (e.g., maximum stay, minimum connection, date-range boundaries).

## Status
FR-07 and FR-11 are explicitly **BLOCKED** pending the official specification. They are not counted as complete in any score. No behavior was invented.