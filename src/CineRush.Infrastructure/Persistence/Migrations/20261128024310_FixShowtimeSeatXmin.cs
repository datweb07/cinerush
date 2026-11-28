using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CineRush.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixShowtimeSeatXmin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 'xmin' is a built-in PostgreSQL system column; drop the unintended user column 'row_version'.
            migrationBuilder.DropColumn(
                name: "row_version",
                table: "showtime_seats");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "row_version",
                table: "showtime_seats",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }
    }
}
