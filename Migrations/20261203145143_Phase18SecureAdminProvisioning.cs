using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AirlineReservation.Migrations
{
    /// <inheritdoc />
    public partial class Phase18SecureAdminProvisioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Users",
                keyColumn: "UserId",
                keyValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "UserId", "Address", "Age", "CreatedAt", "Email", "FirstName", "Gender", "LastName", "LoginId", "Password", "PasswordHash", "PhoneNumber", "PreferredCreditCard", "Role", "SkyMiles", "UpdatedAt" },
                values: new object[] { 1, null, null, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "demo@example.com", "Demo", null, "Traveler", null, "ChangeMe123!", null, null, null, 2, 2500, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) });
        }
    }
}
