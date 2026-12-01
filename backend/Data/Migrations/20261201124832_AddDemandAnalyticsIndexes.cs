using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCommute.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDemandAnalyticsIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bus_bookings_bus_id",
                table: "bus_bookings");

            migrationBuilder.CreateIndex(
                name: "ix_trips_created_at",
                table: "trips",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_bus_id_created_at",
                table: "bus_bookings",
                columns: new[] { "bus_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_created_at",
                table: "bus_bookings",
                column: "created_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_trips_created_at",
                table: "trips");

            migrationBuilder.DropIndex(
                name: "ix_bus_bookings_bus_id_created_at",
                table: "bus_bookings");

            migrationBuilder.DropIndex(
                name: "ix_bus_bookings_created_at",
                table: "bus_bookings");

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_bus_id",
                table: "bus_bookings",
                column: "bus_id");
        }
    }
}
