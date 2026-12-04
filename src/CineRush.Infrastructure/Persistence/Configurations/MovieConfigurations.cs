using CineRush.Domain.Entities;
using CineRush.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;

namespace CineRush.Infrastructure.Persistence.Configurations;

public sealed class MovieConfiguration : IEntityTypeConfiguration<Movie>
{
    public void Configure(EntityTypeBuilder<Movie> builder)
    {
        builder.ToTable("movies");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(220).IsRequired();
        builder.Property(x => x.Synopsis).HasColumnType("text").IsRequired();
        builder.Property(x => x.Director).HasMaxLength(150).IsRequired();
        builder.Property(x => x.CastList).HasColumnType("text").IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.PosterUrl).HasMaxLength(500);
        builder.Property(x => x.PosterPublicId).HasMaxLength(255);
        builder.Property(x => x.RatingLabel).HasMaxLength(16).IsRequired();
        builder.Property(x => x.BackdropUrl).HasMaxLength(500);
        builder.Property(x => x.TrailerUrl).HasMaxLength(500);
        builder.Property(x => x.Language).HasMaxLength(80).HasDefaultValue("Tiếng Anh - Phụ đề Việt").IsRequired();
        builder.Property(x => x.Format).HasMaxLength(60).HasDefaultValue("2D").IsRequired();
        builder.Property(x => x.IsFeatured).HasDefaultValue(false).IsRequired();

        // PostgreSQL Full-Text Search generated column + GIN index (shadow property keeps Domain EF/Npgsql-free)
        builder.Property<NpgsqlTsVector>("SearchVector")
            .HasColumnName("search_vector")
            .HasColumnType("tsvector")
            .HasComputedColumnSql(
                "to_tsvector('simple', coalesce(title, '') || ' ' || coalesce(director, '') || ' ' || coalesce(cast_list, ''))",
                stored: true);

        builder.HasIndex(x => x.Slug).IsUnique();
        builder.HasIndex("SearchVector")
            .HasDatabaseName("ix_movies_search_vector_gin")
            .HasMethod("gin");
        builder.HasIndex(x => x.Title)
            .HasDatabaseName("ix_movies_title_trgm")
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");
        builder.HasIndex(x => new { x.Status, x.ReleaseDate, x.Id })
            .HasDatabaseName("ix_movies_status_release_date_id")
            .IsDescending(false, true, true);
    }
}

public sealed class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> builder)
    {
        builder.ToTable("genres");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(100).IsRequired();

        builder.HasIndex(x => x.Name).IsUnique();
        builder.HasIndex(x => x.Slug).IsUnique();
    }
}

public sealed class MovieGenreConfiguration : IEntityTypeConfiguration<MovieGenre>
{
    public void Configure(EntityTypeBuilder<MovieGenre> builder)
    {
        builder.ToTable("movie_genres");
        builder.HasKey(x => new { x.MovieId, x.GenreId });

        builder.HasOne(x => x.Movie)
            .WithMany(m => m.MovieGenres)
            .HasForeignKey(x => x.MovieId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Genre)
            .WithMany(g => g.MovieGenres)
            .HasForeignKey(x => x.GenreId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MovieReviewConfiguration : IEntityTypeConfiguration<MovieReview>
{
    public void Configure(EntityTypeBuilder<MovieReview> builder)
    {
        builder.ToTable("movie_reviews");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Comment).HasMaxLength(2000).IsRequired();

        builder.HasOne(x => x.Movie)
            .WithMany(m => m.Reviews)
            .HasForeignKey(x => x.MovieId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.MovieId, x.UserId }).IsUnique();
    }
}
