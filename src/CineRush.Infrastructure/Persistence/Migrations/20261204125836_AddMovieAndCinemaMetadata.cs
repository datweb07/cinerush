using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CineRush.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMovieAndCinemaMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "backdrop_url",
                table: "movies",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "format",
                table: "movies",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "2D");

            migrationBuilder.AddColumn<bool>(
                name: "is_featured",
                table: "movies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "language",
                table: "movies",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Tiếng Anh - Phụ đề Việt");

            migrationBuilder.AddColumn<string>(
                name: "trailer_url",
                table: "movies",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "image_url",
                table: "cinemas",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "latitude",
                table: "cinemas",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "longitude",
                table: "cinemas",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "opening_hours",
                table: "cinemas",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "08:00 - 23:30");

            migrationBuilder.AddColumn<string>(
                name: "phone",
                table: "cinemas",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_cinemas_active_city_name",
                table: "cinemas",
                columns: new[] { "is_active", "city", "name" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_cinemas_active_city_name",
                table: "cinemas");

            migrationBuilder.DropColumn(
                name: "backdrop_url",
                table: "movies");

            migrationBuilder.DropColumn(
                name: "format",
                table: "movies");

            migrationBuilder.DropColumn(
                name: "is_featured",
                table: "movies");

            migrationBuilder.DropColumn(
                name: "language",
                table: "movies");

            migrationBuilder.DropColumn(
                name: "trailer_url",
                table: "movies");

            migrationBuilder.DropColumn(
                name: "image_url",
                table: "cinemas");

            migrationBuilder.DropColumn(
                name: "latitude",
                table: "cinemas");

            migrationBuilder.DropColumn(
                name: "longitude",
                table: "cinemas");

            migrationBuilder.DropColumn(
                name: "opening_hours",
                table: "cinemas");

            migrationBuilder.DropColumn(
                name: "phone",
                table: "cinemas");
        }
    }
}
