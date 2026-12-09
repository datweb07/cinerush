using CineRush.Domain.Entities;
using CineRush.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class CinemaConfiguration : IEntityTypeConfiguration<Cinema>
{
    public void Configure(EntityTypeBuilder<Cinema> builder)
    {
        builder.ToTable("cinemas");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.City).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Address).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(40);
        builder.Property(x => x.ImageUrl).HasMaxLength(500);
        builder.Property(x => x.OpeningHours).HasMaxLength(120).HasDefaultValue("08:00 - 23:30").IsRequired();
        builder.HasIndex(x => new { x.IsActive, x.City, x.Name })
            .HasDatabaseName("ix_cinemas_active_city_name");
    }
}

public sealed class AuditoriumConfiguration : IEntityTypeConfiguration<Auditorium>
{
    public void Configure(EntityTypeBuilder<Auditorium> builder)
    {
        builder.ToTable("auditoriums");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(80).IsRequired();
        builder.Property(x => x.AisleAfterColumns).HasMaxLength(200);
        builder.Property(x => x.Experience).HasMaxLength(32).HasDefaultValue("Standard").IsRequired();
        builder.Property(x => x.LayoutVersion).HasDefaultValue(1).IsRequired();

        builder.HasOne(x => x.Cinema)
            .WithMany(c => c.Auditoriums)
            .HasForeignKey(x => x.CinemaId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.CinemaId, x.Name }).IsUnique();
    }
}

public sealed class SeatConfiguration : IEntityTypeConfiguration<Seat>
{
    public void Configure(EntityTypeBuilder<Seat> builder)
    {
        builder.ToTable("seats");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.RowLabel).HasMaxLength(8).IsRequired();
        builder.Property(x => x.SeatType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.IsAccessible).HasDefaultValue(false).IsRequired();
        builder.Ignore(x => x.SeatCode);

        builder.HasOne(x => x.Auditorium)
            .WithMany(a => a.Seats)
            .HasForeignKey(x => x.AuditoriumId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.AuditoriumId, x.RowLabel, x.ColNumber }).IsUnique();
    }
}

public sealed class ShowtimeConfiguration : IEntityTypeConfiguration<Showtime>
{
    public void Configure(EntityTypeBuilder<Showtime> builder)
    {
        builder.ToTable("showtimes");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.BasePrice).HasPrecision(12, 2);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.HasOne(x => x.Movie)
            .WithMany(m => m.Showtimes)
            .HasForeignKey(x => x.MovieId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Auditorium)
            .WithMany(a => a.Showtimes)
            .HasForeignKey(x => x.AuditoriumId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.MovieId, x.Status, x.EndsAt, x.StartsAt })
            .HasDatabaseName("ix_showtimes_movie_status_ends_starts");
    }
}

public sealed class ShowtimeSeatConfiguration : IEntityTypeConfiguration<ShowtimeSeat>
{
    public void Configure(EntityTypeBuilder<ShowtimeSeat> builder)
    {
        builder.ToTable("showtime_seats");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Price).HasPrecision(12, 2);

        // PostgreSQL 'xmin' system column as optimistic concurrency token
        builder.Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        builder.HasOne(x => x.Showtime)
            .WithMany(s => s.ShowtimeSeats)
            .HasForeignKey(x => x.ShowtimeId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Seat)
            .WithMany()
            .HasForeignKey(x => x.SeatId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Booking)
            .WithMany(b => b.ShowtimeSeats)
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.HeldByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        // Core double-booking safeguard: one seat row per showtime
        builder.HasIndex(x => new { x.ShowtimeId, x.SeatId }).IsUnique();
        builder.HasIndex(x => new { x.ShowtimeId, x.Status, x.HoldExpiresAt })
            .HasDatabaseName("ix_showtime_seats_showtime_status_expires");
    }
}
