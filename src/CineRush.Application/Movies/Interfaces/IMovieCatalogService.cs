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
        CancellationToken cancellationToken = default);

    Task<MovieDetailDto> GetMovieDetailAsync(Guid movieId, CancellationToken cancellationToken = default);
}
