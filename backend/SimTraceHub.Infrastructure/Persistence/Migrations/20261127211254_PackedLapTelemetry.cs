using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimTraceHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PackedLapTelemetry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "packed_lap_telemetry",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lap_number = table.Column<int>(type: "integer", nullable: false),
                    sample_count = table.Column<int>(type: "integer", nullable: false),
                    start_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    end_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    format = table.Column<short>(type: "smallint", nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    packed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_packed_lap_telemetry", x => new { x.session_id, x.lap_number });
                    table.ForeignKey(
                        name: "fk_packed_lap_telemetry_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Packed data is already gzip: store it out of line without a second (useless) compression pass.
            migrationBuilder.Sql("ALTER TABLE packed_lap_telemetry ALTER COLUMN data SET STORAGE EXTERNAL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "packed_lap_telemetry");
        }
    }
}
