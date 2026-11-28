using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace CineRush.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSearchAndPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_showtimes_movie_id",
                table: "showtimes");

            migrationBuilder.DropIndex(
                name: "ix_bookings_user_id",
                table: "bookings");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<NpgsqlTsVector>(
                name: "search_vector",
                table: "movies",
                type: "tsvector",
                nullable: true,
                computedColumnSql: "to_tsvector('simple', coalesce(title, '') || ' ' || coalesce(director, '') || ' ' || coalesce(cast_list, ''))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_showtimes_movie_status_ends_starts",
                table: "showtimes",
                columns: new[] { "movie_id", "status", "ends_at", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_showtime_seats_showtime_status_expires",
                table: "showtime_seats",
                columns: new[] { "showtime_id", "status", "hold_expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_movies_search_vector_gin",
                table: "movies",
                column: "search_vector")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_movies_status_release_date_id",
                table: "movies",
                columns: new[] { "status", "release_date", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_movies_title_trgm",
                table: "movies",
                column: "title")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_bookings_status_expires_at",
                table: "bookings",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_bookings_user_created_at",
                table: "bookings",
                columns: new[] { "user_id", "created_at" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_showtimes_movie_status_ends_starts",
                table: "showtimes");

            migrationBuilder.DropIndex(
                name: "ix_showtime_seats_showtime_status_expires",
                table: "showtime_seats");

            migrationBuilder.DropIndex(
                name: "ix_movies_search_vector_gin",
                table: "movies");

            migrationBuilder.DropIndex(
                name: "ix_movies_status_release_date_id",
                table: "movies");

            migrationBuilder.DropIndex(
                name: "ix_movies_title_trgm",
                table: "movies");

            migrationBuilder.DropIndex(
                name: "ix_bookings_status_expires_at",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "ix_bookings_user_created_at",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "search_vector",
                table: "movies");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateIndex(
                name: "ix_showtimes_movie_id",
                table: "showtimes",
                column: "movie_id");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_user_id",
                table: "bookings",
                column: "user_id");
        }
    }
}
