using CineRush.Application.Movies.DTOs;
using CineRush.Domain.Enums;

namespace CineRush.Application.Movies.Interfaces;

public interface IMovieCatalogService
{
    Task<PagedResult<MovieSummaryDto>> GetMoviesAsync(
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
        string? city = null);

    Task<CursorPagedResult<MovieSummaryDto>> GetMoviesByCursorAsync(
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
        string? city = null);

    Task<MovieDetailDto> GetMovieDetailAsync(
        Guid movieId,
        bool bypassCache = false,
        CancellationToken cancellationToken = default);

    Task<MovieDetailDto> GetMovieDetailBySlugAsync(
        string slug,
        bool bypassCache = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<MovieSuggestionDto>> SuggestMoviesAsync(
        string query,
        int limit = 6,
        CancellationToken cancellationToken = default);

    Task<MovieFilterOptionsDto> GetFilterOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<HomePageDataDto> GetHomePageDataAsync(
        CancellationToken cancellationToken = default);
}
