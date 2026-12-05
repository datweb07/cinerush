using CineRush.Application.Movies.DTOs;

namespace CineRush.Application.Movies.Interfaces;

public interface IMovieRecommendationService
{
    Task<IReadOnlyCollection<MovieSummaryDto>> GetRecommendedMoviesAsync(
        Guid? userId,
        Guid? excludeMovieId = null,
        int take = 6,
        CancellationToken cancellationToken = default);
}
