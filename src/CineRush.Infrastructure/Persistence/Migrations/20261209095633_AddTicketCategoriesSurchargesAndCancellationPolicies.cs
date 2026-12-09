using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CineRush.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTicketCategoriesSurchargesAndCancellationPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "requires_id_check",
                table: "tickets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ticket_category_code",
                table: "tickets",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "hold_extended",
                table: "showtime_seats",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "cinema_id",
                table: "pricing_rules",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "days_of_week_mask",
                table: "pricing_rules",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "experience",
                table: "pricing_rules",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "flat_override_price",
                table: "pricing_rules",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ticket_category_code",
                table: "pricing_rules",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "valid_from",
                table: "pricing_rules",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "valid_to",
                table: "pricing_rules",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cancellation_reason",
                table: "bookings",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "price_breakdown_json",
                table: "bookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "refund_amount",
                table: "bookings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cancellation_policy_tiers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    min_hours_before_showtime = table.Column<double>(type: "double precision", nullable: false),
                    refund_percentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    allow_cancellation = table.Column<bool>(type: "boolean", nullable: false),
                    description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cancellation_policy_tiers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "seat_surcharge_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    seat_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    experience = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    multiplier = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    flat_surcharge = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_seat_surcharge_rules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ticket_categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    discount_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    discount_value = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    online_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    pos_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    requires_id_check = table.Column<bool>(type: "boolean", nullable: false),
                    min_age = table.Column<int>(type: "integer", nullable: true),
                    max_age = table.Column<int>(type: "integer", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ticket_categories", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cancellation_policy_tiers_active_hours",
                table: "cancellation_policy_tiers",
                columns: new[] { "is_active", "min_hours_before_showtime" });

            migrationBuilder.CreateIndex(
                name: "ix_seat_surcharge_rules_active_priority",
                table: "seat_surcharge_rules",
                columns: new[] { "is_active", "priority" });

            migrationBuilder.CreateIndex(
                name: "ix_ticket_categories_active_order",
                table: "ticket_categories",
                columns: new[] { "is_active", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_ticket_categories_code",
                table: "ticket_categories",
                column: "code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cancellation_policy_tiers");

            migrationBuilder.DropTable(
                name: "seat_surcharge_rules");

            migrationBuilder.DropTable(
                name: "ticket_categories");

            migrationBuilder.DropColumn(
                name: "requires_id_check",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "ticket_category_code",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "hold_extended",
                table: "showtime_seats");

            migrationBuilder.DropColumn(
                name: "cinema_id",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "days_of_week_mask",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "experience",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "flat_override_price",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "ticket_category_code",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "valid_from",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "valid_to",
                table: "pricing_rules");

            migrationBuilder.DropColumn(
                name: "cancellation_reason",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "price_breakdown_json",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "refund_amount",
                table: "bookings");
        }
    }
}
