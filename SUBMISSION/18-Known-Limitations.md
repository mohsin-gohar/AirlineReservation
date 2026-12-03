# Phase 18 — Known Limitations

1. **SQL Server not executed here.** Migrations exist and the model snapshot is consistent, but no fresh SQL Server migration was run in this environment. EF InMemory tests are NOT proof of SQL Server compatibility.
2. **No real payment gateway.** Production startup fails closed unless an implemented provider is named; the sandbox gateway is Development/Staging only.
3. **No real email delivery verified.** SMTP adapter exists and is selected when configured; the logging adapter is explicitly marked PREVIEW and never claims delivery.
4. **Extended cabins absent.** First/Club/smoking combinations are not implemented; inventory is Economy/Business only. Adding them requires a schema change + migration + tests.
5. **Connecting (>2 legs) reschedule** is rejected with a clear message; only round-trip (2 legs) reschedules atomically.
6. **Reschedule history** updates existing rows in place (audit via `UpdatedAt` + notification) rather than creating immutable version rows.
7. **MVC integration tests** (WebApplicationFactory) are not included; form binding relies on `[Bind(Prefix="Request")]` verified by inspection/build.
8. **Browser/responsive/console E2E** not executed (no browser automation in this environment).
9. **CI** not run (no push/remote permitted).