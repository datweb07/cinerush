using CineRush.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class SeatBlockConfiguration : IEntityTypeConfiguration<SeatBlock>
{
    public void Configure(EntityTypeBuilder<SeatBlock> builder)
    {
        builder.ToTable("seat_blocks");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Reason).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(300);

        builder.HasIndex(x => new { x.ShowtimeId, x.IsActive }).HasDatabaseName("ix_seat_blocks_showtime_active");
        builder.HasIndex(x => new { x.ShowtimeSeatId, x.IsActive }).HasDatabaseName("ix_seat_blocks_seat_active");
    }
}

public sealed class CashShiftConfiguration : IEntityTypeConfiguration<CashShift>
{
    public void Configure(EntityTypeBuilder<CashShift> builder)
    {
        builder.ToTable("cash_shifts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.OpeningCash).HasPrecision(14, 2);
        builder.Property(x => x.ExpectedCash).HasPrecision(14, 2);
        builder.Property(x => x.ActualCash).HasPrecision(14, 2);
        builder.Property(x => x.Variance).HasPrecision(14, 2);
        builder.Property(x => x.CardAndTransferTotal).HasPrecision(14, 2);
        builder.Property(x => x.WalletTotal).HasPrecision(14, 2);
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(400);

        builder.HasIndex(x => new { x.StaffUserId, x.Status }).HasDatabaseName("ix_cash_shifts_staff_status");
        builder.HasIndex(x => new { x.CinemaId, x.OpenedAt }).HasDatabaseName("ix_cash_shifts_cinema_opened");
    }
}

public sealed class CinemaStaffAssignmentConfiguration : IEntityTypeConfiguration<CinemaStaffAssignment>
{
    public void Configure(EntityTypeBuilder<CinemaStaffAssignment> builder)
    {
        builder.ToTable("cinema_staff_assignments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.RoleScope).HasMaxLength(40).IsRequired();

        builder.HasIndex(x => new { x.UserId, x.CinemaId }).IsUnique().HasDatabaseName("ix_cinema_staff_user_cinema");
    }
}
