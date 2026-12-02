# Database Setup and Migration Guide

## Providers
- **Development (default):** EF Core InMemory (`Database:Provider = InMemory`). No SQL Server needed; `DbInitializer` calls `EnsureCreatedAsync`.
- **SQL Server:** set `Database:Provider` to anything other than `InMemory` (or run in a non-Development environment) and provide `ConnectionStrings:DefaultConnection`.

## Migrations
Migrations live in `Migrations/`. Apply at startup (`DbInitializer` calls `MigrateAsync`) or manually:
```
dotnet ef database update --project AirlineReservation --startup-project AirlineReservation
```

## Phase 17 schema change
`Phase17ComplianceSchema`:
- Drops the **unique** index on `Cities.CityName` and recreates it **non-unique** (same-name cities in different regions).
- Adds seed scenarios: Springfield (IL/MA), Lahore (unserviced, nearest = New York, 320 km), overnight flight AR707, and its schedule/fares.

## Seeding
- `HasData` provides deterministic reference data.
- Development in-memory refresh (`RefreshDemoFlightDatesAsync`) spreads demo flights into the near future so the 90-day search window is populated. This never runs against SQL Server.

## Clean demo dataset
For a clean SQL Server demo, drop/recreate the database and let `MigrateAsync` + `HasData` seed it. Do not mutate production data.