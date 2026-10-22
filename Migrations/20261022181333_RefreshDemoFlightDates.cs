using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AirlineReservation.Migrations
{
    /// <inheritdoc />
    public partial class RefreshDemoFlightDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 3,
                column: "DepartureDate",
                value: new DateTime(2030, 8, 10, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 4,
                column: "DepartureDate",
                value: new DateTime(2030, 8, 15, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 5,
                column: "DepartureDate",
                value: new DateTime(2030, 9, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 6,
                column: "DepartureDate",
                value: new DateTime(2030, 9, 12, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 3,
                column: "DepartureDate",
                value: new DateTime(2030, 8, 10, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 4,
                column: "DepartureDate",
                value: new DateTime(2030, 8, 15, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 5,
                column: "DepartureDate",
                value: new DateTime(2030, 9, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 6,
                column: "DepartureDate",
                value: new DateTime(2030, 9, 12, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "UserId",
                keyValue: 1,
                columns: new[] { "Password", "PasswordHash" },
                values: new object[] { "", "AQAAAAIAAYagAAAAEPsCHQWEyJ5gXTGhP+vAw/tKClIuY8SzFVtHZd4l6tAPxctqOUMato2Lkr5VqMIlZw==" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 3,
                column: "DepartureDate",
                value: new DateTime(2026, 9, 25, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 4,
                column: "DepartureDate",
                value: new DateTime(2026, 9, 26, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 5,
                column: "DepartureDate",
                value: new DateTime(2026, 10, 2, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "FlightSchedules",
                keyColumn: "FlightScheduleId",
                keyValue: 6,
                column: "DepartureDate",
                value: new DateTime(2026, 10, 5, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 3,
                column: "DepartureDate",
                value: new DateTime(2026, 9, 25, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 4,
                column: "DepartureDate",
                value: new DateTime(2026, 9, 26, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 5,
                column: "DepartureDate",
                value: new DateTime(2026, 10, 2, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Flights",
                keyColumn: "FlightId",
                keyValue: 6,
                column: "DepartureDate",
                value: new DateTime(2026, 10, 5, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "UserId",
                keyValue: 1,
                columns: new[] { "Password", "PasswordHash" },
                values: new object[] { "ChangeMe123!", null });
        }
    }
}
