using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CineRush.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWalletGiftCardInvoiceFoodInventoryAndBirthdayRewards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "cinema_id",
                table: "vouchers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "experience",
                table: "vouchers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "max_uses_per_user",
                table: "vouchers",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "movie_id",
                table: "vouchers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "stackable_with_points",
                table: "vouchers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ticket_category_code",
                table: "vouchers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pickup_code",
                table: "order_food_items",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pickup_note",
                table: "order_food_items",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "min_annual_spend_vnd",
                table: "membership_tiers",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "birthday_rewards",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reward_year = table.Column<int>(type: "integer", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_birthday_rewards", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cinema_food_inventories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cinema_id = table.Column<Guid>(type: "uuid", nullable: false),
                    food_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_quantity = table.Column<int>(type: "integer", nullable: false),
                    is_available = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cinema_food_inventories", x => x.id);
                    table.ForeignKey(
                        name: "fk_cinema_food_inventories_cinemas_cinema_id",
                        column: x => x.cinema_id,
                        principalTable: "cinemas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_cinema_food_inventories_food_items_food_item_id",
                        column: x => x.food_item_id,
                        principalTable: "food_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gift_cards",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    initial_balance = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    remaining_balance = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    purchased_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recipient_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    recipient_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    redeemed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    redeemed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gift_cards", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "invoice_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tax_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    company_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    company_address = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    recipient_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wallet_accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    balance = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wallet_accounts", x => x.id);
                    table.ForeignKey(
                        name: "fk_wallet_accounts_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "wallet_ledger_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    amount_delta = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    reference_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wallet_ledger_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_wallet_ledger_entries_wallet_accounts_wallet_account_id",
                        column: x => x.wallet_account_id,
                        principalTable: "wallet_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_birthday_rewards_user_year",
                table: "birthday_rewards",
                columns: new[] { "user_id", "reward_year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cinema_food_inventories_food_item_id",
                table: "cinema_food_inventories",
                column: "food_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_cinema_food_inventory_pair",
                table: "cinema_food_inventories",
                columns: new[] { "cinema_id", "food_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gift_cards_code",
                table: "gift_cards",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_requests_booking_id",
                table: "invoice_requests",
                column: "booking_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_requests_number",
                table: "invoice_requests",
                column: "invoice_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallet_accounts_user_id",
                table: "wallet_accounts",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallet_ledger_entries_wallet_account_id",
                table: "wallet_ledger_entries",
                column: "wallet_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_wallet_ledger_idempotency_key",
                table: "wallet_ledger_entries",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallet_ledger_user_created",
                table: "wallet_ledger_entries",
                columns: new[] { "user_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "birthday_rewards");

            migrationBuilder.DropTable(
                name: "cinema_food_inventories");

            migrationBuilder.DropTable(
                name: "gift_cards");

            migrationBuilder.DropTable(
                name: "invoice_requests");

            migrationBuilder.DropTable(
                name: "wallet_ledger_entries");

            migrationBuilder.DropTable(
                name: "wallet_accounts");

            migrationBuilder.DropColumn(
                name: "cinema_id",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "experience",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "max_uses_per_user",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "movie_id",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "stackable_with_points",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "ticket_category_code",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "pickup_code",
                table: "order_food_items");

            migrationBuilder.DropColumn(
                name: "pickup_note",
                table: "order_food_items");

            migrationBuilder.DropColumn(
                name: "min_annual_spend_vnd",
                table: "membership_tiers");
        }
    }
}
