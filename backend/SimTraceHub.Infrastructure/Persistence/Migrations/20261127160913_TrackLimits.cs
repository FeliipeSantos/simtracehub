using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimTraceHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrackLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "limits_json",
                table: "tracks",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "limits_updated_at",
                table: "tracks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "track_limit_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    track_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_track_limit_requests", x => x.id);
                    table.ForeignKey(
                        name: "fk_track_limit_requests_tracks_track_id",
                        column: x => x.track_id,
                        principalTable: "tracks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_track_limit_requests_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_track_limit_requests_track_id_user_id",
                table: "track_limit_requests",
                columns: new[] { "track_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_track_limit_requests_user_id",
                table: "track_limit_requests",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "track_limit_requests");

            migrationBuilder.DropColumn(
                name: "limits_json",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "limits_updated_at",
                table: "tracks");
        }
    }
}
