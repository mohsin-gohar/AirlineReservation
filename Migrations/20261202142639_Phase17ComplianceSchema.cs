using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AirlineReservation.Migrations
{
    /// <inheritdoc />
    public partial class Phase17ComplianceSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Cities_CityName",
                table: "Cities");

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 1,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { "USA", "New York" });

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 2,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { "USA", "California" });

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 3,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { "USA", "Illinois" });

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 4,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { "USA", "Florida" });

            migrationBuilder.InsertData(
                table: "Cities",
                columns: new[] { "CityId", "CityName", "Country", "DistanceToNearestServicedCity", "NearestServicedCityId", "StateOrRegion" },
                values: new object[,]
                {
                    { 5, "Springfield", "USA", null, null, "Illinois" },
                    { 6, "Springfield", "USA", null, null, "Massachusetts" },
                    { 7, "Lahore", "Pakistan", 320m, 1, "Punjab" }
                });

            migrationBuilder.InsertData(
                table: "Flights",
                columns: new[] { "FlightId", "ArrivalTime", "BusinessSeats", "DepartureDate", "DepartureTime", "DestinationAirportId", "DestinationCityId", "Duration", "EconomySeats", "FlightNumber", "FlightStatus", "OriginAirportId", "OriginCityId", "TicketPrice" },
                values: new object[] { 7, new TimeSpan(0, 2, 0, 0, 0), 14, new DateTime(2026, 10, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 23, 30, 0, 0), 2, 2, "6h 30m", 140, "AR707", 0, 1, 1, 349.99m });

            migrationBuilder.InsertData(
                table: "FlightSchedules",
                columns: new[] { "FlightScheduleId", "AvailableBusinessSeats", "AvailableEconomySeats", "DepartureDate", "FlightId", "Status" },
                values: new object[] { 7, 14, 140, new DateTime(2026, 10, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), 7, 0 });

            migrationBuilder.InsertData(
                table: "FlightFares",
                columns: new[] { "FlightFareId", "BasePrice", "CurrentPrice", "FlightScheduleId", "SeatClassId" },
                values: new object[,]
                {
                    { 13, 349.99m, 349.99m, 7, 1 },
                    { 14, 699.99m, 699.99m, 7, 2 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Cities_CityName",
                table: "Cities",
                column: "CityName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Cities_CityName",
                table: "Cities");

            migrationBuilder.DeleteData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 5);

            migrationBuilder.DeleteData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 6);

            migrationBuilder.DeleteData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 7);

            migrationBuilder.DeleteData(
                table: "FlightFares",
                keyColumn: "FlightFareId",
                keyValue: 13);

            migrationBuilder.DeleteData(
                table: "FlightFares",
                keyColumn: "FlightFareId",
                keyValue: 14);

            migrationBuilder.DeleteData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 7);

            migrationBuilder.DeleteData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 7);

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 1,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 2,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 3,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Cities",
                keyColumn: "CityId",
                keyValue: 4,
                columns: new[] { "Country", "StateOrRegion" },
                values: new object[] { null, null });

            migrationBuilder.CreateIndex(
                name: "IX_Cities_CityName",
                table: "Cities",
                column: "CityName",
                unique: true);
        }
    }
}
