# Installation Guide (Windows)

## Prerequisites
- .NET SDK 8.0 (verified with 8.0.428).
- SQL Server (LocalDB / Express / Developer) **or** run in Development with the in-memory provider.
- A browser.

## Steps
1. Clone / extract the repository.
2. Open a terminal in the project folder (contains `AirlineReservation.sln`).
3. Restore and build:
   ```
   dotnet restore AirlineReservation.sln
   dotnet build AirlineReservation.sln --no-restore --nologo
   ```
4. (Optional) Run tests:
   ```
   dotnet test AirlineReservation.sln --nologo
   ```
5. Run the app:
   ```
   dotnet run --project AirlineReservation
   ```
6. Open the printed URL (default `http://localhost:5085`).

## Configuration
- `appsettings.json` — `ConnectionStrings:DefaultConnection` (SQL Server).
- `appsettings.Development.json` — `Database:Provider = InMemory` for a zero-setup demo; set to `SqlServer` to use SQL Server.
- `Notifications:Provider` = `smtp` (+ `Notifications:Smtp:*`) to send real email; otherwise a clearly-marked preview/log adapter is used.

## Demo account (Development)
- Email `demo@example.com`, password `ChangeMe123!` (Admin). The password is hashed on first run.