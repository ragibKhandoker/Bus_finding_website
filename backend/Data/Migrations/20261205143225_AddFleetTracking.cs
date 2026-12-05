using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartCommute.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFleetTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "assigned_driver_id",
                table: "owner_buses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "driver_link_accepted_at",
                table: "owner_buses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "driver_link_requested_at",
                table: "owner_buses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "driver_link_status",
                table: "owner_buses",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "last_history_at",
                table: "live_locations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "last_history_latitude",
                table: "live_locations",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "last_history_longitude",
                table: "live_locations",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "off_route_meters",
                table: "live_locations",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "off_route_streak",
                table: "live_locations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "owner_bus_id",
                table: "live_locations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "bus_location_points",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    owner_bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                    latitude = table.Column<double>(type: "double precision", nullable: false),
                    longitude = table.Column<double>(type: "double precision", nullable: false),
                    speed = table.Column<double>(type: "double precision", nullable: true),
                    accuracy = table.Column<double>(type: "double precision", nullable: true),
                    heading = table.Column<double>(type: "double precision", nullable: true),
                    recorded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bus_location_points", x => x.id);
                    table.ForeignKey(
                        name: "fk_bus_location_points_driver_trips_trip_id",
                        column: x => x.trip_id,
                        principalTable: "driver_trips",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_bus_location_points_owner_buses_owner_bus_id",
                        column: x => x.owner_bus_id,
                        principalTable: "owner_buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fleet_alerts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transport_owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    latitude = table.Column<double>(type: "double precision", nullable: true),
                    longitude = table.Column<double>(type: "double precision", nullable: true),
                    distance_meters = table.Column<double>(type: "double precision", nullable: true),
                    delay_minutes = table.Column<int>(type: "integer", nullable: true),
                    message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    resolved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    resolved_by_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fleet_alerts", x => x.id);
                    table.CheckConstraint("ck_fleet_alerts_type", "type IN ('ROUTE_DEVIATION', 'GPS_OFFLINE', 'DELAYED')");
                    table.ForeignKey(
                        name: "fk_fleet_alerts_driver_trips_trip_id",
                        column: x => x.trip_id,
                        principalTable: "driver_trips",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_fleet_alerts_owner_buses_owner_bus_id",
                        column: x => x.owner_bus_id,
                        principalTable: "owner_buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_fleet_alerts_transport_owners_transport_owner_id",
                        column: x => x.transport_owner_id,
                        principalTable: "transport_owners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_fleet_alerts_users_driver_id",
                        column: x => x.driver_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_owner_buses_assigned_driver_id",
                table: "owner_buses",
                column: "assigned_driver_id",
                unique: true,
                filter: "deleted_at IS NULL AND assigned_driver_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_live_locations_owner_bus_id",
                table: "live_locations",
                column: "owner_bus_id");

            migrationBuilder.CreateIndex(
                name: "ix_bus_location_points_owner_bus_id_recorded_at",
                table: "bus_location_points",
                columns: new[] { "owner_bus_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_bus_location_points_recorded_at",
                table: "bus_location_points",
                column: "recorded_at");

            migrationBuilder.CreateIndex(
                name: "ix_bus_location_points_trip_id_recorded_at",
                table: "bus_location_points",
                columns: new[] { "trip_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_fleet_alerts_driver_id",
                table: "fleet_alerts",
                column: "driver_id");

            migrationBuilder.CreateIndex(
                name: "ix_fleet_alerts_owner_bus_id_started_at",
                table: "fleet_alerts",
                columns: new[] { "owner_bus_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_fleet_alerts_transport_owner_id_started_at",
                table: "fleet_alerts",
                columns: new[] { "transport_owner_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_fleet_alerts_trip_id_type",
                table: "fleet_alerts",
                columns: new[] { "trip_id", "type" },
                unique: true,
                filter: "ended_at IS NULL AND trip_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_live_locations_owner_buses_owner_bus_id",
                table: "live_locations",
                column: "owner_bus_id",
                principalTable: "owner_buses",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_owner_buses_users_assigned_driver_id",
                table: "owner_buses",
                column: "assigned_driver_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_live_locations_owner_buses_owner_bus_id",
                table: "live_locations");

            migrationBuilder.DropForeignKey(
                name: "fk_owner_buses_users_assigned_driver_id",
                table: "owner_buses");

            migrationBuilder.DropTable(
                name: "bus_location_points");

            migrationBuilder.DropTable(
                name: "fleet_alerts");

            migrationBuilder.DropIndex(
                name: "ix_owner_buses_assigned_driver_id",
                table: "owner_buses");

            migrationBuilder.DropIndex(
                name: "ix_live_locations_owner_bus_id",
                table: "live_locations");

            migrationBuilder.DropColumn(
                name: "assigned_driver_id",
                table: "owner_buses");

            migrationBuilder.DropColumn(
                name: "driver_link_accepted_at",
                table: "owner_buses");

            migrationBuilder.DropColumn(
                name: "driver_link_requested_at",
                table: "owner_buses");

            migrationBuilder.DropColumn(
                name: "driver_link_status",
                table: "owner_buses");

            migrationBuilder.DropColumn(
                name: "last_history_at",
                table: "live_locations");

            migrationBuilder.DropColumn(
                name: "last_history_latitude",
                table: "live_locations");

            migrationBuilder.DropColumn(
                name: "last_history_longitude",
                table: "live_locations");

            migrationBuilder.DropColumn(
                name: "off_route_meters",
                table: "live_locations");

            migrationBuilder.DropColumn(
                name: "off_route_streak",
                table: "live_locations");

            migrationBuilder.DropColumn(
                name: "owner_bus_id",
                table: "live_locations");
        }
    }
}
