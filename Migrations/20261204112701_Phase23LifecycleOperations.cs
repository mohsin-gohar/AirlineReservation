using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AirlineReservation.Migrations
{
    /// <inheritdoc />
    public partial class Phase23LifecycleOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LifecycleOperations",
                columns: table => new
                {
                    LifecycleOperationId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    OperationType = table.Column<int>(type: "int", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: true),
                    ReversesOperationId = table.Column<int>(type: "int", nullable: true),
                    MilesReversed = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LifecycleOperations", x => x.LifecycleOperationId);
                    table.ForeignKey(
                        name: "FK_LifecycleOperations_LifecycleOperations_ReversesOperationId",
                        column: x => x.ReversesOperationId,
                        principalTable: "LifecycleOperations",
                        principalColumn: "LifecycleOperationId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LifecycleOperations_BookingId_OperationType",
                table: "LifecycleOperations",
                columns: new[] { "BookingId", "OperationType" });

            migrationBuilder.CreateIndex(
                name: "IX_LifecycleOperations_OperationKey",
                table: "LifecycleOperations",
                column: "OperationKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LifecycleOperations_ReversesOperationId",
                table: "LifecycleOperations",
                column: "ReversesOperationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LifecycleOperations");
        }
    }
}
