using CineRush.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.UnsubscribeToken).HasMaxLength(80).IsRequired();

        builder.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("ix_notification_preferences_user_id");
        builder.HasIndex(x => x.UnsubscribeToken).IsUnique().HasDatabaseName("ix_notification_preferences_token");
    }
}
