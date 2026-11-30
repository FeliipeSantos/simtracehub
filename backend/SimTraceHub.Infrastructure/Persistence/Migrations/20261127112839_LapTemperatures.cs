using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimTraceHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LapTemperatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float>(
                name: "air_temp_c",
                table: "laps",
                type: "real",
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "track_temp_c",
                table: "laps",
                type: "real",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "air_temp_c",
                table: "laps");

            migrationBuilder.DropColumn(
                name: "track_temp_c",
                table: "laps");
        }
    }
}
