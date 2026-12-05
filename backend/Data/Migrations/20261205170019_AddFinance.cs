using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCommute.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFinance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fuel_expenses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transport_owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fuel_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    unit = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    purchased_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    station_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    receipt_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    receipt_content_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fuel_expenses", x => x.id);
                    table.CheckConstraint("ck_fuel_expenses_fuel_type", "fuel_type IN ('DIESEL','CNG','PETROL','OTHER')");
                    table.CheckConstraint("ck_fuel_expenses_positive", "quantity > 0 AND unit_price > 0 AND total_amount > 0");
                    table.CheckConstraint("ck_fuel_expenses_unit", "unit IN ('LITRE','CUBIC_METRE')");
                    table.ForeignKey(
                        name: "fk_fuel_expenses_driver_trips_trip_id",
                        column: x => x.trip_id,
                        principalTable: "driver_trips",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_fuel_expenses_owner_buses_owner_bus_id",
                        column: x => x.owner_bus_id,
                        principalTable: "owner_buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_fuel_expenses_transport_owners_transport_owner_id",
                        column: x => x.transport_owner_id,
                        principalTable: "transport_owners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "operating_expenses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transport_owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    spent_on = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    receipt_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    receipt_content_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_operating_expenses", x => x.id);
                    table.CheckConstraint("ck_operating_expenses_category", "category IN ('DRIVER','HELPER','TOLL','MAINTENANCE','PARKING','FOOD','OTHER')");
                    table.CheckConstraint("ck_operating_expenses_positive", "amount > 0");
                    table.ForeignKey(
                        name: "fk_operating_expenses_driver_trips_trip_id",
                        column: x => x.trip_id,
                        principalTable: "driver_trips",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_operating_expenses_owner_buses_owner_bus_id",
                        column: x => x.owner_bus_id,
                        principalTable: "owner_buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_operating_expenses_transport_owners_transport_owner_id",
                        column: x => x.transport_owner_id,
                        principalTable: "transport_owners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "revenue_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transport_owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    received_on = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revenue_entries", x => x.id);
                    table.CheckConstraint("ck_revenue_entries_positive", "amount > 0");
                    table.CheckConstraint("ck_revenue_entries_source", "source IN ('TICKET_CASH','CONTRACT','OTHER')");
                    table.ForeignKey(
                        name: "fk_revenue_entries_driver_trips_trip_id",
                        column: x => x.trip_id,
                        principalTable: "driver_trips",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_revenue_entries_owner_buses_owner_bus_id",
                        column: x => x.owner_bus_id,
                        principalTable: "owner_buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_revenue_entries_transport_owners_transport_owner_id",
                        column: x => x.transport_owner_id,
                        principalTable: "transport_owners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fuel_expenses_owner_bus_id_purchased_at",
                table: "fuel_expenses",
                columns: new[] { "owner_bus_id", "purchased_at" });

            migrationBuilder.CreateIndex(
                name: "ix_fuel_expenses_transport_owner_id_purchased_at",
                table: "fuel_expenses",
                columns: new[] { "transport_owner_id", "purchased_at" });

            migrationBuilder.CreateIndex(
                name: "ix_fuel_expenses_trip_id",
                table: "fuel_expenses",
                column: "trip_id");

            migrationBuilder.CreateIndex(
                name: "ix_operating_expenses_owner_bus_id_spent_on",
                table: "operating_expenses",
                columns: new[] { "owner_bus_id", "spent_on" });

            migrationBuilder.CreateIndex(
                name: "ix_operating_expenses_transport_owner_id_spent_on",
                table: "operating_expenses",
                columns: new[] { "transport_owner_id", "spent_on" });

            migrationBuilder.CreateIndex(
                name: "ix_operating_expenses_trip_id",
                table: "operating_expenses",
                column: "trip_id");

            migrationBuilder.CreateIndex(
                name: "ix_revenue_entries_owner_bus_id_received_on",
                table: "revenue_entries",
                columns: new[] { "owner_bus_id", "received_on" });

            migrationBuilder.CreateIndex(
                name: "ix_revenue_entries_transport_owner_id_received_on",
                table: "revenue_entries",
                columns: new[] { "transport_owner_id", "received_on" });

            migrationBuilder.CreateIndex(
                name: "ix_revenue_entries_trip_id",
                table: "revenue_entries",
                column: "trip_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fuel_expenses");

            migrationBuilder.DropTable(
                name: "operating_expenses");

            migrationBuilder.DropTable(
                name: "revenue_entries");
        }
    }
}
