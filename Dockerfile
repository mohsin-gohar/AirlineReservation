# Multi-stage build for the AirlineReservation ASP.NET Core app.
# Build:  docker build -t airline-reservation .
# Run:    see docker-compose.yml (SQL Server + Redis + app)

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore first so image layers are cached when only source changes.
COPY ["AirlineReservation.csproj", "./"]
RUN dotnet restore "AirlineReservation.csproj"

COPY . .
RUN dotnet publish "AirlineReservation.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "AirlineReservation.dll"]
