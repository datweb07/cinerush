using CineRush.Domain.Entities;
using CineRush.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class WalletAccountConfiguration : IEntityTypeConfiguration<WalletAccount>
{
    public void Configure(EntityTypeBuilder<WalletAccount> builder)
    {
        builder.ToTable("wallet_accounts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Balance).HasPrecision(14, 2);
        builder.Property(x => x.Currency).HasMaxLength(8).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("ix_wallet_accounts_user_id");
    }
}

public sealed class WalletLedgerEntryConfiguration : IEntityTypeConfiguration<WalletLedgerEntry>
{
    public void Configure(EntityTypeBuilder<WalletLedgerEntry> builder)
    {
        builder.ToTable("wallet_ledger_entries");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.EntryType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.AmountDelta).HasPrecision(14, 2);
        builder.Property(x => x.BalanceAfter).HasPrecision(14, 2);
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();

        builder.HasOne(x => x.WalletAccount)
            .WithMany(w => w.LedgerEntries)
            .HasForeignKey(x => x.WalletAccountId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.IdempotencyKey).IsUnique().HasDatabaseName("ix_wallet_ledger_idempotency_key");
        builder.HasIndex(x => new { x.UserId, x.CreatedAt }).HasDatabaseName("ix_wallet_ledger_user_created");
    }
}

public sealed class GiftCardConfiguration : IEntityTypeConfiguration<GiftCard>
{
    public void Configure(EntityTypeBuilder<GiftCard> builder)
    {
        builder.ToTable("gift_cards");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.InitialBalance).HasPrecision(14, 2);
        builder.Property(x => x.RemainingBalance).HasPrecision(14, 2);
        builder.Property(x => x.RecipientEmail).HasMaxLength(256);
        builder.Property(x => x.RecipientName).HasMaxLength(150);
        builder.Property(x => x.Message).HasMaxLength(500);

        builder.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ix_gift_cards_code");
    }
}

public sealed class InvoiceRequestConfiguration : IEntityTypeConfiguration<InvoiceRequest>
{
    public void Configure(EntityTypeBuilder<InvoiceRequest> builder)
    {
        builder.ToTable("invoice_requests");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.InvoiceNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.TaxCode).HasMaxLength(32).IsRequired();
        builder.Property(x => x.CompanyName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CompanyAddress).HasMaxLength(400).IsRequired();
        builder.Property(x => x.RecipientEmail).HasMaxLength(256).IsRequired();
        builder.Property(x => x.TotalAmount).HasPrecision(14, 2);
        builder.Property(x => x.Status).HasMaxLength(32).IsRequired();

        builder.HasIndex(x => x.BookingId).IsUnique().HasDatabaseName("ix_invoice_requests_booking_id");
        builder.HasIndex(x => x.InvoiceNumber).IsUnique().HasDatabaseName("ix_invoice_requests_number");
    }
}

public sealed class CinemaFoodInventoryConfiguration : IEntityTypeConfiguration<CinemaFoodInventory>
{
    public void Configure(EntityTypeBuilder<CinemaFoodInventory> builder)
    {
        builder.ToTable("cinema_food_inventories");
        builder.HasKey(x => x.Id);

        builder.HasOne(x => x.Cinema)
            .WithMany()
            .HasForeignKey(x => x.CinemaId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.FoodItem)
            .WithMany()
            .HasForeignKey(x => x.FoodItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.CinemaId, x.FoodItemId }).IsUnique().HasDatabaseName("ix_cinema_food_inventory_pair");
    }
}

public sealed class BirthdayRewardConfiguration : IEntityTypeConfiguration<BirthdayReward>
{
    public void Configure(EntityTypeBuilder<BirthdayReward> builder)
    {
        builder.ToTable("birthday_rewards");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.VoucherCode).HasMaxLength(50).IsRequired();

        builder.HasIndex(x => new { x.UserId, x.RewardYear }).IsUnique().HasDatabaseName("ix_birthday_rewards_user_year");
    }
}
