using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCommute.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBusOwnerRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_users_role",
                table: "users");

            migrationBuilder.CreateTable(
                name: "transport_owners",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    organization_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    registration_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    trade_license_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    office_address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    organization_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    organization_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    representative_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    representative_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    representative_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    representative_designation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    nid_number_encrypted = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    nid_number_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nid_number_last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    verification_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rejection_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reviewed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transport_owners", x => x.id);
                    table.CheckConstraint("ck_transport_owners_status", "verification_status IN ('PENDING', 'APPROVED', 'REJECTED')");
                    table.CheckConstraint("ck_transport_owners_type", "organization_type IN ('Individual Bus Owner', 'Transport Company', 'Bus Owners'' Association')");
                    table.ForeignKey(
                        name: "fk_transport_owners_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "transport_owner_documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transport_owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    private_storage_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    file_size = table.Column<long>(type: "bigint", nullable: false),
                    uploaded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transport_owner_documents", x => x.id);
                    table.CheckConstraint("ck_transport_owner_documents_type", "document_type IN ('trade_license', 'registration_certificate', 'representative_id', 'organization_logo')");
                    table.ForeignKey(
                        name: "fk_transport_owner_documents_transport_owners_transport_owner_",
                        column: x => x.transport_owner_id,
                        principalTable: "transport_owners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "transport_owner_verification_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transport_owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: true),
                    previous_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    new_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transport_owner_verification_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_transport_owner_verification_history_transport_owners_trans",
                        column: x => x.transport_owner_id,
                        principalTable: "transport_owners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_transport_owner_verification_history_users_admin_id",
                        column: x => x.admin_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_role",
                table: "users",
                sql: "role IN ('commuter', 'driver', 'admin', 'bus_owner')");

            migrationBuilder.CreateIndex(
                name: "ix_transport_owner_documents_transport_owner_id_document_type",
                table: "transport_owner_documents",
                columns: new[] { "transport_owner_id", "document_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transport_owner_verification_history_admin_id",
                table: "transport_owner_verification_history",
                column: "admin_id");

            migrationBuilder.CreateIndex(
                name: "ix_transport_owner_verification_history_transport_owner_id_cre",
                table: "transport_owner_verification_history",
                columns: new[] { "transport_owner_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_transport_owners_nid_number_hash",
                table: "transport_owners",
                column: "nid_number_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transport_owners_registration_number",
                table: "transport_owners",
                column: "registration_number",
                unique: true,
                filter: "registration_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_transport_owners_trade_license_number",
                table: "transport_owners",
                column: "trade_license_number",
                unique: true,
                filter: "trade_license_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_transport_owners_user_id",
                table: "transport_owners",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transport_owners_verification_status_submitted_at",
                table: "transport_owners",
                columns: new[] { "verification_status", "submitted_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "transport_owner_documents");

            migrationBuilder.DropTable(
                name: "transport_owner_verification_history");

            migrationBuilder.DropTable(
                name: "transport_owners");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_role",
                table: "users");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_role",
                table: "users",
                sql: "role IN ('commuter', 'driver', 'admin')");
        }
    }
}
