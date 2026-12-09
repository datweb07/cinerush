using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CineRush.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditorium3dGeometryAndAccessibleSeat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_accessible",
                table: "seats",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "aisle_after_columns",
                table: "auditoriums",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "experience",
                table: "auditoriums",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Standard");

            migrationBuilder.AddColumn<int>(
                name: "layout_version",
                table: "auditoriums",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<double>(
                name: "riser_height_m",
                table: "auditoriums",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "row_pitch_m",
                table: "auditoriums",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "screen_curvature",
                table: "auditoriums",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "screen_distance_m",
                table: "auditoriums",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "screen_height_m",
                table: "auditoriums",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "screen_width_m",
                table: "auditoriums",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "seat_pitch_m",
                table: "auditoriums",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_accessible",
                table: "seats");

            migrationBuilder.DropColumn(
                name: "aisle_after_columns",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "experience",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "layout_version",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "riser_height_m",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "row_pitch_m",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "screen_curvature",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "screen_distance_m",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "screen_height_m",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "screen_width_m",
                table: "auditoriums");

            migrationBuilder.DropColumn(
                name: "seat_pitch_m",
                table: "auditoriums");
        }
    }
}
