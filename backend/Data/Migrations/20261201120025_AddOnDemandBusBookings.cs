using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCommute.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOnDemandBusBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications");

            migrationBuilder.AddColumn<int>(
                name: "reserved_seats",
                table: "individual_buses",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "bus_bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    passenger_id = table.Column<Guid>(type: "uuid", nullable: false),
                    individual_bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    pickup_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    pickup_lat = table.Column<double>(type: "double precision", nullable: false),
                    pickup_lng = table.Column<double>(type: "double precision", nullable: false),
                    pickup_order = table.Column<int>(type: "integer", nullable: false),
                    destination_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    destination_lat = table.Column<double>(type: "double precision", nullable: false),
                    destination_lng = table.Column<double>(type: "double precision", nullable: false),
                    destination_order = table.Column<int>(type: "integer", nullable: false),
                    distance_km = table.Column<double>(type: "double precision", nullable: false),
                    fare = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    payment_method = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    payment_status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    payment_confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    payment_confirmed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    accepted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    rejected_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    boarded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    expired_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    acted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    approach_notified_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bus_bookings", x => x.id);
                    table.CheckConstraint("ck_bus_bookings_direction", "pickup_order <> destination_order");
                    table.CheckConstraint("ck_bus_bookings_fare", "fare >= 0");
                    table.CheckConstraint("ck_bus_bookings_payment_method", "payment_method = 'CASH'");
                    table.CheckConstraint("ck_bus_bookings_payment_status", "payment_status IN ('PENDING','PAID')");
                    table.CheckConstraint("ck_bus_bookings_status", "status IN ('PENDING','ACCEPTED','BOARDED','COMPLETED','REJECTED','CANCELLED','EXPIRED')");
                    table.ForeignKey(
                        name: "fk_bus_bookings_buses_bus_id",
                        column: x => x.bus_id,
                        principalTable: "buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bus_bookings_individual_buses_individual_bus_id",
                        column: x => x.individual_bus_id,
                        principalTable: "individual_buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bus_bookings_users_passenger_id",
                        column: x => x.passenger_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications",
                sql: "category IN ('general', 'account', 'friend', 'ride', 'reward', 'sos', 'bus-favourite', 'bus-fare', 'bus-availability', 'bus-reminder', 'bus-route', 'booking')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_individual_buses_reserved_seats",
                table: "individual_buses",
                sql: "reserved_seats >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_bus_id",
                table: "bus_bookings",
                column: "bus_id");

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_code",
                table: "bus_bookings",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_individual_bus_id_status",
                table: "bus_bookings",
                columns: new[] { "individual_bus_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_one_active_per_passenger",
                table: "bus_bookings",
                column: "passenger_id",
                unique: true,
                filter: "status IN ('PENDING','ACCEPTED','BOARDED')");

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_passenger_id_created_at",
                table: "bus_bookings",
                columns: new[] { "passenger_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_payment_confirmed_at",
                table: "bus_bookings",
                column: "payment_confirmed_at");

            migrationBuilder.CreateIndex(
                name: "ix_bus_bookings_status_expires_at",
                table: "bus_bookings",
                columns: new[] { "status", "expires_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bus_bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_individual_buses_reserved_seats",
                table: "individual_buses");

            migrationBuilder.DropColumn(
                name: "reserved_seats",
                table: "individual_buses");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications",
                sql: "category IN ('general', 'account', 'friend', 'ride', 'reward', 'sos', 'bus-favourite', 'bus-fare', 'bus-availability', 'bus-reminder', 'bus-route')");
        }
    }
}
