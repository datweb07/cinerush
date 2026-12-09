using System.Globalization;
using System.Text;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.DTOs;
using CineRush.Application.Movies.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace CineRush.Infrastructure.Movies;

public sealed class MovieCatalogService : IMovieCatalogService
{
    private const string CatalogNamespace = "movies";
    private static readonly TimeSpan CatalogCacheTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DetailCacheTtl = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan SuggestCacheTtl = TimeSpan.FromSeconds(60);

    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ICacheService _cache;

    public MovieCatalogService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        ICacheService cache)
    {
        _db = db;
        _clock = clock;
        _cache = cache;
    }

    public async Task<PagedResult<MovieSummaryDto>> GetMoviesAsync(
        MovieStatus? status,
        string? search,
        string? genreSlug,
        int page = 1,
        int pageSize = 12,
        MovieSearchMode searchMode = MovieSearchMode.FtsTrgm,
        bool bypassCache = false,
        CancellationToken cancellationToken = default,
        string? ratingLabel = null,
        string? language = null,
        string? format = null,
        string? sortBy = null,
        string? timeOfDay = null,
        string? city = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        if (bypassCache)
        {
            return await QueryMoviesOffsetAsync(
                status, search, genreSlug, ratingLabel, language, format, sortBy, timeOfDay, city, page, pageSize, searchMode, cancellationToken);
        }

        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var normalizedSearch = (search ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedGenre = (genreSlug ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedRating = (ratingLabel ?? string.Empty).Trim().ToUpperInvariant();
        var normalizedLang = (language ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedFormat = (format ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedSort = (sortBy ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedTime = (timeOfDay ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedCity = (city ?? string.Empty).Trim().ToLowerInvariant();

        var cacheKey =
            $"cinerush:movies:v{version}:offset:{status}:{normalizedGenre}:{normalizedRating}:{normalizedLang}:{normalizedFormat}:{normalizedSort}:{normalizedTime}:{normalizedCity}:{searchMode}:{normalizedSearch}:p{page}:s{pageSize}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => QueryMoviesOffsetAsync(
                status, search, genreSlug, ratingLabel, language, format, sortBy, timeOfDay, city, page, pageSize, searchMode, ct),
            CatalogCacheTtl,
            cancellationToken);
    }

    public async Task<CursorPagedResult<MovieSummaryDto>> GetMoviesByCursorAsync(
        MovieStatus? status,
        string? search,
        string? genreSlug,
        string? cursor = null,
        int pageSize = 12,
        MovieSearchMode searchMode = MovieSearchMode.FtsTrgm,
        bool bypassCache = false,
        CancellationToken cancellationToken = default,
        string? ratingLabel = null,
        string? language = null,
        string? format = null,
        string? timeOfDay = null,
        string? city = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 50);

        if (bypassCache)
        {
            return await QueryMoviesCursorAsync(
                status, search, genreSlug, ratingLabel, language, format, timeOfDay, city, cursor, pageSize, searchMode, cancellationToken);
        }

        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var normalizedSearch = (search ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedGenre = (genreSlug ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedRating = (ratingLabel ?? string.Empty).Trim().ToUpperInvariant();
        var normalizedLang = (language ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedFormat = (format ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedTime = (timeOfDay ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedCity = (city ?? string.Empty).Trim().ToLowerInvariant();

        var cacheKey =
            $"cinerush:movies:v{version}:cursor:{status}:{normalizedGenre}:{normalizedRating}:{normalizedLang}:{normalizedFormat}:{normalizedTime}:{normalizedCity}:{searchMode}:{normalizedSearch}:c{cursor ?? "first"}:s{pageSize}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => QueryMoviesCursorAsync(
                status, search, genreSlug, ratingLabel, language, format, timeOfDay, city, cursor, pageSize, searchMode, ct),
            CatalogCacheTtl,
            cancellationToken);
    }

    public async Task<MovieDetailDto> GetMovieDetailAsync(
        Guid movieId,
        bool bypassCache = false,
        CancellationToken cancellationToken = default)
    {
        if (bypassCache)
        {
            return await QueryMovieDetailAsync(movieId, cancellationToken);
        }

        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var cacheKey = $"cinerush:movies:v{version}:detail:{movieId:N}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => QueryMovieDetailAsync(movieId, ct),
            DetailCacheTtl,
            cancellationToken);
    }

    public async Task<MovieDetailDto> GetMovieDetailBySlugAsync(
        string slug,
        bool bypassCache = false,
        CancellationToken cancellationToken = default)
    {
        var normalizedSlug = (slug ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedSlug))
            throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        if (bypassCache)
        {
            var id = await ResolveMovieIdBySlugAsync(normalizedSlug, cancellationToken);
            return await QueryMovieDetailAsync(id, cancellationToken);
        }

        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var cacheKey = $"cinerush:movies:v{version}:slug:{normalizedSlug}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            async ct =>
            {
                var id = await ResolveMovieIdBySlugAsync(normalizedSlug, ct);
                return await QueryMovieDetailAsync(id, ct);
            },
            DetailCacheTtl,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<MovieSuggestionDto>> SuggestMoviesAsync(
        string query,
        int limit = 6,
        CancellationToken cancellationToken = default)
    {
        var term = (query ?? string.Empty).Trim();
        if (term.Length < 2)
            return Array.Empty<MovieSuggestionDto>();

        limit = Math.Clamp(limit, 1, 10);
        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var cacheKey = $"cinerush:movies:v{version}:suggest:{term.ToLowerInvariant()}:{limit}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => QuerySuggestionsAsync(term, limit, ct),
            SuggestCacheTtl,
            cancellationToken);
    }

    public async Task<MovieFilterOptionsDto> GetFilterOptionsAsync(CancellationToken cancellationToken = default)
    {
        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var cacheKey = $"cinerush:movies:v{version}:filter-options";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            async ct =>
            {
                var genres = await _db.Genres
                    .AsNoTracking()
                    .OrderBy(g => g.Name)
                    .Select(g => new MovieGenreOptionDto(g.Name, g.Slug))
                    .ToListAsync(ct);

                var ratings = await _db.Movies
                    .AsNoTracking()
                    .Select(m => m.RatingLabel)
                    .Distinct()
                    .OrderBy(r => r)
                    .ToListAsync(ct);

                var languages = await _db.Movies
                    .AsNoTracking()
                    .Select(m => m.Language)
                    .Distinct()
                    .OrderBy(l => l)
                    .ToListAsync(ct);

                var formats = await _db.Movies
                    .AsNoTracking()
                    .Select(m => m.Format)
                    .Distinct()
                    .OrderBy(f => f)
                    .ToListAsync(ct);

                return new MovieFilterOptionsDto(genres, ratings, languages, formats);
            },
            CatalogCacheTtl,
            cancellationToken);
    }

    public async Task<HomePageDataDto> GetHomePageDataAsync(CancellationToken cancellationToken = default)
    {
        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var cacheKey = $"cinerush:movies:v{version}:homepage";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => QueryHomePageDataAsync(ct),
            TimeSpan.FromSeconds(90),
            cancellationToken);
    }

    private async Task<Guid> ResolveMovieIdBySlugAsync(string normalizedSlug, CancellationToken cancellationToken)
    {
        var movieId = await _db.Movies
            .AsNoTracking()
            .Where(m => m.Slug == normalizedSlug)
            .Select(m => (Guid?)m.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (!movieId.HasValue)
            throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        return movieId.Value;
    }

    private async Task<IReadOnlyCollection<MovieSuggestionDto>> QuerySuggestionsAsync(
        string term,
        int limit,
        CancellationToken cancellationToken)
    {
        return await _db.Movies
            .AsNoTracking()
            .Where(m =>
                m.Status != MovieStatus.Archived &&
                (EF.Property<NpgsqlTsVector>(m, "SearchVector")
                     .Matches(EF.Functions.PlainToTsQuery("simple", term)) ||
                 EF.Functions.TrigramsAreSimilar(m.Title, term) ||
                 EF.Functions.ILike(m.Title, $"%{term}%")))
            .OrderByDescending(m => m.Status == MovieStatus.NowShowing)
            .ThenByDescending(m => m.ReleaseDate)
            .Take(limit)
            .Select(m => new MovieSuggestionDto(
                m.Id,
                m.Title,
                m.Slug,
                m.PosterUrl,
                m.RatingLabel,
                m.DurationMinutes,
                m.ReleaseDate,
                m.Format))
            .ToListAsync(cancellationToken);
    }

    private async Task<HomePageDataDto> QueryHomePageDataAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        var featured = await _db.Movies
            .AsNoTracking()
            .Where(m => m.Status == MovieStatus.NowShowing)
            .OrderByDescending(m => m.IsFeatured)
            .ThenByDescending(m => m.ReleaseDate)
            .ThenByDescending(m => m.Id)
            .Take(4)
            .Select(m => new FeaturedMovieDto(
                m.Id,
                m.Title,
                m.Slug,
                m.Synopsis,
                m.Director,
                m.DurationMinutes,
                m.ReleaseDate,
                m.RatingLabel,
                m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
                m.BackdropUrl,
                m.TrailerUrl,
                m.Format))
            .ToListAsync(cancellationToken);

        var nowShowing = await _db.Movies
            .AsNoTracking()
            .Where(m => m.Status == MovieStatus.NowShowing)
            .OrderByDescending(m => m.ReleaseDate)
            .ThenByDescending(m => m.Id)
            .Take(8)
            .Select(m => new MovieSummaryDto(
                m.Id,
                m.Title,
                m.Slug,
                m.Director,
                m.DurationMinutes,
                m.ReleaseDate,
                m.Status,
                m.RatingLabel,
                m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
                m.Language,
                m.Format,
                m.IsFeatured))
            .ToListAsync(cancellationToken);

        var comingSoon = await _db.Movies
            .AsNoTracking()
            .Where(m => m.Status == MovieStatus.ComingSoon)
            .OrderBy(m => m.ReleaseDate)
            .ThenByDescending(m => m.Id)
            .Take(8)
            .Select(m => new MovieSummaryDto(
                m.Id,
                m.Title,
                m.Slug,
                m.Director,
                m.DurationMinutes,
                m.ReleaseDate,
                m.Status,
                m.RatingLabel,
                m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
                m.Language,
                m.Format,
                m.IsFeatured))
            .ToListAsync(cancellationToken);

        var popular = await _db.Movies
            .AsNoTracking()
            .Where(m => m.Status == MovieStatus.NowShowing)
            .OrderByDescending(m => m.Showtimes
                .SelectMany(s => s.Bookings)
                .Count(b => b.Status == BookingStatus.Confirmed))
            .ThenByDescending(m => m.Reviews.Count)
            .ThenByDescending(m => m.ReleaseDate)
            .Take(4)
            .Select(m => new MovieSummaryDto(
                m.Id,
                m.Title,
                m.Slug,
                m.Director,
                m.DurationMinutes,
                m.ReleaseDate,
                m.Status,
                m.RatingLabel,
                m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
                m.Language,
                m.Format,
                m.IsFeatured))
            .ToListAsync(cancellationToken);

        var activePromotions = await _db.Vouchers
            .AsNoTracking()
            .Where(v => v.IsActive && v.ValidFrom <= now && v.ValidTo >= now &&
                        (v.UsageLimit == 0 || v.UsedCount < v.UsageLimit))
            .OrderByDescending(v => v.DiscountValue)
            .Take(3)
            .Select(v => new HomePromotionDto(
                v.Code,
                v.DiscountType,
                v.DiscountValue,
                v.MinOrderAmount,
                v.MaxDiscountAmount,
                v.ValidTo))
            .ToListAsync(cancellationToken);

        var activeCinemas = await _db.Cinemas
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.City)
            .ThenBy(c => c.Name)
            .Take(6)
            .Select(c => new HomeCinemaDto(
                c.Id,
                c.Name,
                c.City,
                c.Address,
                c.Auditoriums.Count))
            .ToListAsync(cancellationToken);

        return new HomePageDataDto(
            featured,
            nowShowing,
            comingSoon,
            popular,
            activePromotions,
            activeCinemas);
    }

    private async Task<PagedResult<MovieSummaryDto>> QueryMoviesOffsetAsync(
        MovieStatus? status,
        string? search,
        string? genreSlug,
        string? ratingLabel,
        string? language,
        string? format,
        string? sortBy,
        string? timeOfDay,
        string? city,
        int page,
        int pageSize,
        MovieSearchMode searchMode,
        CancellationToken cancellationToken)
    {
        var query = BuildFilteredQuery(status, search, genreSlug, ratingLabel, language, format, timeOfDay, city, searchMode);
        var totalCount = await query.CountAsync(cancellationToken);

        var ordered = ApplySort(query, sortBy);

        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new MovieSummaryDto(
                m.Id,
                m.Title,
                m.Slug,
                m.Director,
                m.DurationMinutes,
                m.ReleaseDate,
                m.Status,
                m.RatingLabel,
                m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
                m.Language,
                m.Format,
                m.IsFeatured))
            .ToListAsync(cancellationToken);

        return new PagedResult<MovieSummaryDto>(items, page, pageSize, totalCount);
    }

    private async Task<CursorPagedResult<MovieSummaryDto>> QueryMoviesCursorAsync(
        MovieStatus? status,
        string? search,
        string? genreSlug,
        string? ratingLabel,
        string? language,
        string? format,
        string? timeOfDay,
        string? city,
        string? cursor,
        int pageSize,
        MovieSearchMode searchMode,
        CancellationToken cancellationToken)
    {
        var query = BuildFilteredQuery(status, search, genreSlug, ratingLabel, language, format, timeOfDay, city, searchMode);

        if (TryDecodeCursor(cursor, out var cursorDate, out var cursorId))
        {
            // Keyset seek predicate matching composite index (release_date DESC, id DESC)
            query = query.Where(m =>
                m.ReleaseDate < cursorDate ||
                (m.ReleaseDate == cursorDate && m.Id.CompareTo(cursorId) < 0));
        }

        var fetched = await query
            .OrderByDescending(m => m.ReleaseDate)
            .ThenByDescending(m => m.Id)
            .Take(pageSize + 1)
            .Select(m => new MovieSummaryDto(
                m.Id,
                m.Title,
                m.Slug,
                m.Director,
                m.DurationMinutes,
                m.ReleaseDate,
                m.Status,
                m.RatingLabel,
                m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
                m.Language,
                m.Format,
                m.IsFeatured))
            .ToListAsync(cancellationToken);

        var hasMore = fetched.Count > pageSize;
        var items = hasMore ? fetched.Take(pageSize).ToArray() : fetched.ToArray();
        var nextCursor = hasMore && items.Length > 0
            ? EncodeCursor(items[^1].ReleaseDate, items[^1].Id)
            : null;

        return new CursorPagedResult<MovieSummaryDto>(items, pageSize, nextCursor, hasMore);
    }

    private async Task<MovieDetailDto> QueryMovieDetailAsync(Guid movieId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        // Uses EF Core Compiled Query on hot detail lookup
        var movie = await CompiledQueries.GetMovieByIdWithGenresAsync(_db, movieId);
        if (movie is null)
            throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        // Single projected SQL query (zero N+1 queries)
        var showtimes = await _db.Showtimes
            .AsNoTracking()
            .Where(s => s.MovieId == movieId && s.Status == ShowtimeStatus.Scheduled && s.EndsAt > now)
            .OrderBy(s => s.StartsAt)
            .Select(s => new ShowtimeSummaryDto(
                s.Id,
                s.Auditorium.CinemaId,
                s.Auditorium.Cinema.Name,
                s.Auditorium.Cinema.City,
                s.AuditoriumId,
                s.Auditorium.Name,
                s.StartsAt,
                s.EndsAt,
                s.BasePrice,
                s.ShowtimeSeats.Count(ss =>
                    ss.Status == ShowtimeSeatStatus.Available ||
                    (ss.Status == ShowtimeSeatStatus.Held && ss.HoldExpiresAt != null && ss.HoldExpiresAt <= now)),
                s.ShowtimeSeats.Count))
            .ToListAsync(cancellationToken);

        return new MovieDetailDto(
            movie.Id,
            movie.Title,
            movie.Slug,
            movie.Synopsis,
            movie.Director,
            movie.CastList,
            movie.DurationMinutes,
            movie.ReleaseDate,
            movie.Status,
            movie.RatingLabel,
            movie.PosterUrl,
            movie.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
            showtimes,
            movie.BackdropUrl,
            movie.TrailerUrl,
            movie.Language,
            movie.Format,
            movie.IsFeatured);
    }

    private IQueryable<Movie> BuildFilteredQuery(
        MovieStatus? status,
        string? search,
        string? genreSlug,
        string? ratingLabel,
        string? language,
        string? format,
        string? timeOfDay,
        string? city,
        MovieSearchMode searchMode)
    {
        var query = _db.Movies.AsNoTracking().AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(m => m.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (searchMode == MovieSearchMode.NaiveLike)
            {
                var pattern = $"%{term}%";
                query = query.Where(m =>
                    EF.Functions.ILike(m.Title, pattern) ||
                    EF.Functions.ILike(m.Director, pattern) ||
                    EF.Functions.ILike(m.CastList, pattern));
            }
            else
            {
                // Primary PostgreSQL FTS (GIN on generated tsvector) + pg_trgm GIN fuzzy match on title
                query = query.Where(m =>
                    EF.Property<NpgsqlTsVector>(m, "SearchVector")
                        .Matches(EF.Functions.PlainToTsQuery("simple", term)) ||
                    EF.Functions.TrigramsAreSimilar(m.Title, term) ||
                    EF.Functions.ILike(m.Title, $"%{term}%"));
            }
        }

        if (!string.IsNullOrWhiteSpace(genreSlug))
        {
            var slug = genreSlug.Trim().ToLowerInvariant();
            query = query.Where(m => m.MovieGenres.Any(mg => mg.Genre.Slug == slug));
        }

        if (!string.IsNullOrWhiteSpace(ratingLabel))
        {
            var normalizedRating = ratingLabel.Trim().ToUpperInvariant();
            query = query.Where(m => m.RatingLabel.ToUpper() == normalizedRating);
        }

        if (!string.IsNullOrWhiteSpace(language))
        {
            var langTerm = language.Trim();
            query = query.Where(m => EF.Functions.ILike(m.Language, $"%{langTerm}%"));
        }

        if (!string.IsNullOrWhiteSpace(format))
        {
            var formatTerm = format.Trim();
            query = query.Where(m => EF.Functions.ILike(m.Format, $"%{formatTerm}%"));
        }

        var now = _clock.UtcNow;

        if (!string.IsNullOrWhiteSpace(city) && status != MovieStatus.ComingSoon)
        {
            var cityTerm = city.Trim();
            query = query.Where(m => m.Showtimes.Any(s =>
                s.Status == ShowtimeStatus.Scheduled &&
                s.EndsAt > now &&
                EF.Functions.ILike(s.Auditorium.Cinema.City, cityTerm)));
        }

        if (!string.IsNullOrWhiteSpace(timeOfDay))
        {
            var slot = timeOfDay.Trim().ToLowerInvariant();
            query = slot switch
            {
                "morning" => query.Where(m => m.Showtimes.Any(s =>
                    s.Status == ShowtimeStatus.Scheduled &&
                    s.StartsAt > now &&
                    ((s.StartsAt.Hour + 7) % 24) >= 5 && ((s.StartsAt.Hour + 7) % 24) < 12)),
                "afternoon" => query.Where(m => m.Showtimes.Any(s =>
                    s.Status == ShowtimeStatus.Scheduled &&
                    s.StartsAt > now &&
                    ((s.StartsAt.Hour + 7) % 24) >= 12 && ((s.StartsAt.Hour + 7) % 24) < 17)),
                "evening" => query.Where(m => m.Showtimes.Any(s =>
                    s.Status == ShowtimeStatus.Scheduled &&
                    s.StartsAt > now &&
                    ((s.StartsAt.Hour + 7) % 24) >= 17 && ((s.StartsAt.Hour + 7) % 24) < 22)),
                "late" => query.Where(m => m.Showtimes.Any(s =>
                    s.Status == ShowtimeStatus.Scheduled &&
                    s.StartsAt > now &&
                    (((s.StartsAt.Hour + 7) % 24) >= 22 || ((s.StartsAt.Hour + 7) % 24) < 5))),
                _ => query
            };
        }

        return query;
    }

    private static IOrderedQueryable<Movie> ApplySort(IQueryable<Movie> query, string? sortBy) =>
        (sortBy ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "title_asc" => query.OrderBy(m => m.Title).ThenByDescending(m => m.Id),
            "release_asc" => query.OrderBy(m => m.ReleaseDate).ThenByDescending(m => m.Id),
            "duration_desc" => query.OrderByDescending(m => m.DurationMinutes).ThenByDescending(m => m.Id),
            _ => query.OrderByDescending(m => m.ReleaseDate).ThenByDescending(m => m.Id)
        };

    private static string EncodeCursor(DateOnly releaseDate, Guid id)
    {
        var raw = $"{releaseDate:yyyy-MM-dd}|{id:N}";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static bool TryDecodeCursor(string? cursor, out DateOnly releaseDate, out Guid id)
    {
        releaseDate = default;
        id = default;
        if (string.IsNullOrWhiteSpace(cursor))
            return false;

        try
        {
            var padded = cursor.Replace('-', '+').Replace('_', '/');
            var mod = padded.Length % 4;
            if (mod > 0) padded += new string('=', 4 - mod);

            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
            var parts = decoded.Split('|');
            if (parts.Length != 2)
                return false;

            return DateOnly.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out releaseDate)
                && Guid.TryParseExact(parts[1], "N", out id);
        }
        catch
        {
            return false;
        }
    }
}
