# Phase 26 — Notification Report

**Branch:** `phase26-final-remediation`

- Production requires `Notifications:Provider = smtp` plus valid host / port / sender / EnableSsl; otherwise startup fails (no silent logging fallback).
- Development may use the clearly-labelled logging/preview adapter.
- Worker claims durably and honours the delivery result; never claims "sent" on failure.
- Tests: `Phase26NotificationConfigTests` (8 cases).

## Not tested
Real SMTP delivery (no credentials).