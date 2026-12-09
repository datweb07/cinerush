using CineRush.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class TicketCategoryConfiguration : IEntityTypeConfiguration<TicketCategory>
{
    public void Configure(EntityTypeBuilder<TicketCategory> builder)
    {
        builder.ToTable("ticket_categories");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(400);
        builder.Property(x => x.DiscountType).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(x => x.DiscountValue).HasPrecision(12, 2);

        builder.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ix_ticket_categories_code");
        builder.HasIndex(x => new { x.IsActive, x.SortOrder }).HasDatabaseName("ix_ticket_categories_active_order");
    }
}

public sealed class SeatSurchargeRuleConfiguration : IEntityTypeConfiguration<SeatSurchargeRule>
{
    public void Configure(EntityTypeBuilder<SeatSurchargeRule> builder)
    {
        builder.ToTable("seat_surcharge_rules");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.SeatType).HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.Experience).HasMaxLength(32);
        builder.Property(x => x.Multiplier).HasPrecision(5, 2);
        builder.Property(x => x.FlatSurcharge).HasPrecision(12, 2);

        builder.HasIndex(x => new { x.IsActive, x.Priority }).HasDatabaseName("ix_seat_surcharge_rules_active_priority");
    }
}

public sealed class CancellationPolicyTierConfiguration : IEntityTypeConfiguration<CancellationPolicyTier>
{
    public void Configure(EntityTypeBuilder<CancellationPolicyTier> builder)
    {
        builder.ToTable("cancellation_policy_tiers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.RefundPercentage).HasPrecision(5, 2);
        builder.Property(x => x.Description).HasMaxLength(400);

        builder.HasIndex(x => new { x.IsActive, x.MinHoursBeforeShowtime }).HasDatabaseName("ix_cancellation_policy_tiers_active_hours");
    }
}
