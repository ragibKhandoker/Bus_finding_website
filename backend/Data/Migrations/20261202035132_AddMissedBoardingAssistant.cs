using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCommute.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMissedBoardingAssistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "boarding_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bus_stop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    notify_on_approach = table.Column<bool>(type: "boolean", nullable: false),
                    approach_notified_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boarding_sessions", x => x.id);
                    table.CheckConstraint("ck_boarding_sessions_completed", "status = 'WAITING' OR completed_at IS NOT NULL");
                    table.CheckConstraint("ck_boarding_sessions_direction", "direction IN ('FORWARD','RETURN')");
                    table.CheckConstraint("ck_boarding_sessions_expiry", "expires_at > started_at");
                    table.CheckConstraint("ck_boarding_sessions_status", "status IN ('WAITING','BOARDED','COULD_NOT_BOARD','EXPIRED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_boarding_sessions_bus_stops_bus_stop_id",
                        column: x => x.bus_stop_id,
                        principalTable: "bus_stops",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_boarding_sessions_buses_bus_id",
                        column: x => x.bus_id,
                        principalTable: "buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_boarding_sessions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stop_boarding_stats",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bus_stop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hour = table.Column<int>(type: "integer", nullable: false),
                    day_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    total_reports = table.Column<int>(type: "integer", nullable: false),
                    successful_boardings = table.Column<int>(type: "integer", nullable: false),
                    failed_boardings = table.Column<int>(type: "integer", nullable: false),
                    did_not_stop_reports = table.Column<int>(type: "integer", nullable: false),
                    crowded_reports = table.Column<int>(type: "integer", nullable: false),
                    weighted_successes = table.Column<double>(type: "double precision", nullable: false),
                    effective_sample_size = table.Column<double>(type: "double precision", nullable: false),
                    weighted_success_rate = table.Column<double>(type: "double precision", nullable: false),
                    last_report_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_updated = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stop_boarding_stats", x => x.id);
                    table.CheckConstraint("ck_stop_boarding_stats_counts", "total_reports >= 0 AND successful_boardings >= 0 AND failed_boardings >= 0 AND successful_boardings + failed_boardings = total_reports AND did_not_stop_reports BETWEEN 0 AND failed_boardings AND crowded_reports BETWEEN 0 AND failed_boardings");
                    table.CheckConstraint("ck_stop_boarding_stats_day_type", "day_type IN ('WORKDAY','FRIDAY','SATURDAY','HOLIDAY')");
                    table.CheckConstraint("ck_stop_boarding_stats_hour", "hour BETWEEN 0 AND 23");
                    table.CheckConstraint("ck_stop_boarding_stats_weights", "effective_sample_size >= 0 AND weighted_successes >= 0 AND weighted_successes <= effective_sample_size + 0.000001 AND weighted_success_rate BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "fk_stop_boarding_stats_bus_stops_bus_stop_id",
                        column: x => x.bus_stop_id,
                        principalTable: "bus_stops",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_stop_boarding_stats_buses_bus_id",
                        column: x => x.bus_id,
                        principalTable: "buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "boarding_reports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bus_stop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    crowd_level = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    reported_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    local_hour = table.Column<int>(type: "integer", nullable: false),
                    day_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false),
                    is_suspicious = table.Column<bool>(type: "boolean", nullable: false),
                    suspicious_reason = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boarding_reports", x => x.id);
                    table.CheckConstraint("ck_boarding_reports_crowd_level", "crowd_level IS NULL OR crowd_level IN ('LOW','MEDIUM','HIGH')");
                    table.CheckConstraint("ck_boarding_reports_day_type", "day_type IN ('WORKDAY','FRIDAY','SATURDAY','HOLIDAY')");
                    table.CheckConstraint("ck_boarding_reports_direction", "direction IN ('FORWARD','RETURN')");
                    table.CheckConstraint("ck_boarding_reports_hour", "local_hour BETWEEN 0 AND 23");
                    table.CheckConstraint("ck_boarding_reports_outcome", "(outcome = 'BOARDED' AND reason IS NULL) OR (outcome = 'COULD_NOT_BOARD' AND reason IN ('CROWDED','DID_NOT_STOP','OTHER'))");
                    table.CheckConstraint("ck_boarding_reports_session", "is_demo OR session_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_boarding_reports_boarding_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "boarding_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_boarding_reports_bus_stops_bus_stop_id",
                        column: x => x.bus_stop_id,
                        principalTable: "bus_stops",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_boarding_reports_buses_bus_id",
                        column: x => x.bus_id,
                        principalTable: "buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_boarding_reports_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_boarding_reports_bus_id_bus_stop_id_reported_at",
                table: "boarding_reports",
                columns: new[] { "bus_id", "bus_stop_id", "reported_at" });

            migrationBuilder.CreateIndex(
                name: "ix_boarding_reports_bus_id_reported_at",
                table: "boarding_reports",
                columns: new[] { "bus_id", "reported_at" });

            migrationBuilder.CreateIndex(
                name: "ix_boarding_reports_bus_stop_id_reported_at",
                table: "boarding_reports",
                columns: new[] { "bus_stop_id", "reported_at" });

            migrationBuilder.CreateIndex(
                name: "ix_boarding_reports_one_per_session",
                table: "boarding_reports",
                column: "session_id",
                unique: true,
                filter: "session_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_boarding_reports_reported_at",
                table: "boarding_reports",
                column: "reported_at");

            migrationBuilder.CreateIndex(
                name: "ix_boarding_reports_user_id_created_at",
                table: "boarding_reports",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_boarding_sessions_bus_id_status",
                table: "boarding_sessions",
                columns: new[] { "bus_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_boarding_sessions_bus_stop_id",
                table: "boarding_sessions",
                column: "bus_stop_id");

            migrationBuilder.CreateIndex(
                name: "ix_boarding_sessions_one_waiting_per_user",
                table: "boarding_sessions",
                column: "user_id",
                unique: true,
                filter: "status = 'WAITING'");

            migrationBuilder.CreateIndex(
                name: "ix_boarding_sessions_status_expires_at",
                table: "boarding_sessions",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_boarding_sessions_user_id_created_at",
                table: "boarding_sessions",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stop_boarding_stats_bucket",
                table: "stop_boarding_stats",
                columns: new[] { "bus_id", "bus_stop_id", "hour", "day_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stop_boarding_stats_bus_stop_id",
                table: "stop_boarding_stats",
                column: "bus_stop_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "boarding_reports");

            migrationBuilder.DropTable(
                name: "stop_boarding_stats");

            migrationBuilder.DropTable(
                name: "boarding_sessions");
        }
    }
}
