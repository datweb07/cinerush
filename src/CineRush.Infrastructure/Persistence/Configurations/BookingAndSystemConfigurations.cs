using CineRush.Domain.Entities;
using CineRush.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class VoucherConfiguration : IEntityTypeConfiguration<Voucher>
{
    public void Configure(EntityTypeBuilder<Voucher> builder)
    {
        builder.ToTable("vouchers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.DiscountType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.DiscountValue).HasPrecision(12, 2);
        builder.Property(x => x.MinOrderAmount).HasPrecision(12, 2);
        builder.Property(x => x.MaxDiscountAmount).HasPrecision(12, 2);
        builder.Property(x => x.Experience).HasMaxLength(32);
        builder.Property(x => x.TicketCategoryCode).HasMaxLength(32);

        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("bookings");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.BookingCode).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.SubtotalAmount).HasPrecision(12, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(12, 2);
        builder.Property(x => x.TotalAmount).HasPrecision(12, 2);
        builder.Property(x => x.PriceBreakdownJson).HasColumnType("text");
        builder.Property(x => x.RefundAmount).HasPrecision(12, 2);
        builder.Property(x => x.CancellationReason).HasMaxLength(300);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Showtime)
            .WithMany(s => s.Bookings)
            .HasForeignKey(x => x.ShowtimeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Voucher)
            .WithMany(v => v.Bookings)
            .HasForeignKey(x => x.VoucherId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.BookingCode).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.CreatedAt })
            .HasDatabaseName("ix_bookings_user_created_at")
            .IsDescending(false, true);
        builder.HasIndex(x => new { x.Status, x.ExpiresAt })
            .HasDatabaseName("ix_bookings_status_expires_at");
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Provider).HasMaxLength(50).IsRequired();
        builder.Property(x => x.ProviderTxId).HasMaxLength(120).IsRequired();
        builder.Property(x => x.PaymentMethod).HasMaxLength(40).HasDefaultValue("VietQR").IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(12, 2);

        builder.HasOne(x => x.Booking)
            .WithMany(b => b.Payments)
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.ProviderTxId).IsUnique();
    }
}

public sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("tickets");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TicketCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.QrPayloadHash).HasMaxLength(128).IsRequired();
        builder.Property(x => x.QrImageUrl).HasColumnType("text");
        builder.Property(x => x.QrImagePublicId).HasMaxLength(255);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.TicketCategoryCode).HasMaxLength(32);

        builder.HasOne(x => x.Booking)
            .WithMany(b => b.Tickets)
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ShowtimeSeat)
            .WithMany()
            .HasForeignKey(x => x.ShowtimeSeatId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.CheckedInByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.TicketCode).IsUnique();
        builder.HasIndex(x => x.QrPayloadHash).IsUnique();
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
        builder.Property(x => x.DeviceInfo).HasMaxLength(200);
        builder.Property(x => x.IpAddress).HasMaxLength(64);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.TokenHash).IsUnique();
    }
}

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");
        builder.HasKey(x => x.Key);

        builder.Property(x => x.Key).HasMaxLength(128);
        builder.Property(x => x.RequestHash).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ResponseBody).HasColumnType("text").IsRequired();
    }
}

public sealed class ProcessedMessageConfiguration : IEntityTypeConfiguration<ProcessedMessage>
{
    public void Configure(EntityTypeBuilder<ProcessedMessage> builder)
    {
        builder.ToTable("processed_messages");
        builder.HasKey(x => x.MessageId);

        builder.Property(x => x.ConsumerName).HasMaxLength(150).IsRequired();
    }
}

public sealed class ActiveSeatHoldConfiguration : IEntityTypeConfiguration<ActiveSeatHold>
{
    public void Configure(EntityTypeBuilder<ActiveSeatHold> builder)
    {
        builder.ToTable("active_seat_holds");
        builder.HasKey(x => x.ShowtimeSeatId);

        builder.HasOne(x => x.ShowtimeSeat)
            .WithOne()
            .HasForeignKey<ActiveSeatHold>(x => x.ShowtimeSeatId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class FoodItemConfiguration : IEntityTypeConfiguration<FoodItem>
{
    public void Configure(EntityTypeBuilder<FoodItem> builder)
    {
        builder.ToTable("food_items");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Price).HasPrecision(12, 2);
        builder.Property(x => x.ImageUrl).HasMaxLength(500);
        builder.Property(x => x.IsActive).HasDefaultValue(true).IsRequired();
        builder.Property(x => x.SortOrder).HasDefaultValue(0).IsRequired();

        builder.HasIndex(x => new { x.IsActive, x.SortOrder, x.Name })
            .HasDatabaseName("ix_food_items_active_sort_name");
    }
}

public sealed class OrderFoodItemConfiguration : IEntityTypeConfiguration<OrderFoodItem>
{
    public void Configure(EntityTypeBuilder<OrderFoodItem> builder)
    {
        builder.ToTable("order_food_items");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ItemNameSnapshot).HasMaxLength(150).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(12, 2);
        builder.Property(x => x.LineTotal).HasPrecision(12, 2);

        builder.HasOne(x => x.Booking)
            .WithMany(b => b.FoodItems)
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.FoodItem)
            .WithMany()
            .HasForeignKey(x => x.FoodItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.BookingId)
            .HasDatabaseName("ix_order_food_items_booking_id");
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Type).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(180).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.LinkUrl).HasMaxLength(300);
        builder.Property(x => x.IsRead).HasDefaultValue(false).IsRequired();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt })
            .HasDatabaseName("ix_notifications_user_read_created")
            .IsDescending(false, false, true);
    }
}
