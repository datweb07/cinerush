using CineRush.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class BannerConfiguration : IEntityTypeConfiguration<Banner>
{
    public void Configure(EntityTypeBuilder<Banner> builder)
    {
        builder.ToTable("banners");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Subtitle).HasMaxLength(400);
        builder.Property(x => x.ImageUrl).HasMaxLength(600).IsRequired();
        builder.Property(x => x.LinkUrl).HasMaxLength(500);
        builder.Property(x => x.Placement).HasMaxLength(40).IsRequired();

        builder.HasIndex(x => new { x.Placement, x.IsActive, x.SortOrder })
            .HasDatabaseName("ix_banners_placement_active_sort");
    }
}

public sealed class CmsPageConfiguration : IEntityTypeConfiguration<CmsPage>
{
    public void Configure(EntityTypeBuilder<CmsPage> builder)
    {
        builder.ToTable("cms_pages");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Slug).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Content).IsRequired();

        builder.HasIndex(x => x.Slug).IsUnique();
    }
}

public sealed class FaqItemConfiguration : IEntityTypeConfiguration<FaqItem>
{
    public void Configure(EntityTypeBuilder<FaqItem> builder)
    {
        builder.ToTable("faqs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Question).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Answer).HasMaxLength(3000).IsRequired();

        builder.HasIndex(x => new { x.IsActive, x.SortOrder })
            .HasDatabaseName("ix_faqs_active_sort");
    }
}

public sealed class ContactMessageConfiguration : IEntityTypeConfiguration<ContactMessage>
{
    public void Configure(EntityTypeBuilder<ContactMessage> builder)
    {
        builder.ToTable("contact_messages");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(256).IsRequired();
        builder.Property(x => x.PhoneNumber).HasMaxLength(32);
        builder.Property(x => x.Subject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(32).IsRequired();
        builder.Property(x => x.AdminReply).HasMaxLength(4000);

        builder.HasIndex(x => new { x.Status, x.CreatedAt })
            .HasDatabaseName("ix_contact_messages_status_created");
    }
}

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("system_settings");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Key).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.Group).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();

        builder.HasIndex(x => x.Key).IsUnique();
    }
}

public sealed class TicketCheckInConfiguration : IEntityTypeConfiguration<TicketCheckIn>
{
    public void Configure(EntityTypeBuilder<TicketCheckIn> builder)
    {
        builder.ToTable("ticket_check_ins");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TicketCode).HasMaxLength(80).IsRequired();
        builder.Property(x => x.FailureReason).HasMaxLength(300);

        builder.HasIndex(x => new { x.ShowtimeId, x.CheckedInAt })
            .HasDatabaseName("ix_ticket_check_ins_showtime_time");
        builder.HasIndex(x => x.CheckedInAt)
            .HasDatabaseName("ix_ticket_check_ins_time");
    }
}
