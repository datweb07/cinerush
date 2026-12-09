using CineRush.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ActorEmail).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(80).IsRequired();
        builder.Property(x => x.EntityType).HasMaxLength(80).IsRequired();
        builder.Property(x => x.EntityId).HasMaxLength(128);
        builder.Property(x => x.Summary).HasMaxLength(500).IsRequired();
        builder.Property(x => x.MetadataJson).HasMaxLength(4000);
        builder.Property(x => x.IpAddress).HasMaxLength(64);

        builder.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_audit_logs_created_at");
        builder.HasIndex(x => new { x.EntityType, x.EntityId }).HasDatabaseName("ix_audit_logs_entity");
        builder.HasIndex(x => new { x.ActorUserId, x.CreatedAt }).HasDatabaseName("ix_audit_logs_actor_created");
    }
}

public sealed class PricingRuleConfiguration : IEntityTypeConfiguration<PricingRule>
{
    public void Configure(EntityTypeBuilder<PricingRule> builder)
    {
        builder.ToTable("pricing_rules");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Multiplier).HasPrecision(5, 2);
        builder.Property(x => x.FlatAdjustment).HasPrecision(12, 2);
        builder.Property(x => x.Experience).HasMaxLength(32);
        builder.Property(x => x.TicketCategoryCode).HasMaxLength(32);
        builder.Property(x => x.FlatOverridePrice).HasPrecision(12, 2);

        builder.HasIndex(x => new { x.IsActive, x.Priority }).HasDatabaseName("ix_pricing_rules_active_priority");
    }
}
