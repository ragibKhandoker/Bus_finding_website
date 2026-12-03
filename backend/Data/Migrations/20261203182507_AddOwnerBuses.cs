using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCommute.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOwnerBuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "owner_buses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transport_owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registration_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    registration_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    bus_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    manufacturing_year = table.Column<int>(type: "integer", nullable: true),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    image_storage_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    image_content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_owner_buses", x => x.id);
                    table.CheckConstraint("ck_owner_buses_capacity", "capacity BETWEEN 1 AND 150");
                    table.CheckConstraint("ck_owner_buses_status", "status IN ('ACTIVE', 'INACTIVE')");
                    table.CheckConstraint("ck_owner_buses_type", "bus_type IN ('AC', 'Non-AC')");
                    table.CheckConstraint("ck_owner_buses_year", "manufacturing_year IS NULL OR manufacturing_year BETWEEN 1970 AND 2200");
                    table.ForeignKey(
                        name: "fk_owner_buses_transport_owners_transport_owner_id",
                        column: x => x.transport_owner_id,
                        principalTable: "transport_owners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "owner_bus_documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    private_storage_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    file_size = table.Column<long>(type: "bigint", nullable: false),
                    uploaded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_owner_bus_documents", x => x.id);
                    table.CheckConstraint("ck_owner_bus_documents_type", "document_type IN ('registration_certificate', 'fitness_certificate', 'route_permit', 'other')");
                    table.ForeignKey(
                        name: "fk_owner_bus_documents_owner_buses_owner_bus_id",
                        column: x => x.owner_bus_id,
                        principalTable: "owner_buses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_owner_bus_documents_owner_bus_id_document_type",
                table: "owner_bus_documents",
                columns: new[] { "owner_bus_id", "document_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_owner_buses_registration_key",
                table: "owner_buses",
                column: "registration_key",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_owner_buses_transport_owner_id_created_at",
                table: "owner_buses",
                columns: new[] { "transport_owner_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "owner_bus_documents");

            migrationBuilder.DropTable(
                name: "owner_buses");
        }
    }
}
