using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CineRush.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActiveSeatHolds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "active_seat_holds",
                columns: table => new
                {
                    showtime_seat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_active_seat_holds", x => x.showtime_seat_id);
                    table.ForeignKey(
                        name: "fk_active_seat_holds_showtime_seats_showtime_seat_id",
                        column: x => x.showtime_seat_id,
                        principalTable: "showtime_seats",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_active_seat_holds_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_active_seat_holds_user_id",
                table: "active_seat_holds",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "active_seat_holds");
        }
    }
}
