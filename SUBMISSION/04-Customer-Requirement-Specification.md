# Customer Requirement Specification

Source: Aptech "Airlines Reservation System" assignment (Sections 3.1–3.10). The authoritative mapping is maintained in `AUDIT/APTECH_REQUIREMENTS_MATRIX.md`; this document summarises the customer-facing requirements.

## 3.1 User Registration
Collect user id, password, first/last name, address, phone, email, gender, age and preferred payment method. New accounts start with **0 SkyMiles**. Raw card numbers are never stored (masked reference only). Passwords are hashed.

## 3.2 Guest Access
Guests may search availability but may not block or buy.

## 3.3 Checking Availability
Text city entry with ambiguity handling (same-name cities in different regions), nearest-serviced-city suggestion with distance, direct and connecting route selection, cabin and trip-type and date and passenger input, tabular results with flight number, times, duration, seats.

## 3.4 Fare & Cancellation Rules
Price = sum across the travel party. A cancellation-policy table maps days-before-departure to a refund percentage.

## 3.5 Reservation (Block / Buy / Confirm)
Block a fare (hold) or buy (charge). A hold must be confirmed before it expires (two-week policy). Expiry releases seats.

## 3.6 Cancellation & Refund
Cancel a journey and refund per policy, capped at the net amount actually charged.

## 3.7 Rescheduling
Only confirmed tickets may be rescheduled; fare difference is charged/refunded; a new reference is issued; history is preserved.

## 3.8 Class / Attribute Selection
Economy/Business (and the assignment's First/Club/smoking combinations) must map to real inventory and fare rules, not just labels.

## 3.9 Notifications
Blocking reminders three weeks before departure, schedule-change notices, idempotent retrying delivery.

## 3.10 Administration
Admin/Clerk manage flights, users, cancellation policies and reports.