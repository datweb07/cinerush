using CineRush.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Persistence;

/// <summary>
/// Pre-compiled EF Core queries for hot read paths (eliminates LINQ expression-tree compilation overhead).
/// </summary>
public static class CompiledQueries
{
    public static readonly Func<CineRushDbContext, Guid, Task<Movie?>> GetMovieByIdWithGenresAsync =
        EF.CompileAsyncQuery((CineRushDbContext db, Guid movieId) =>
            db.Movies
                .AsNoTracking()
                .Include(m => m.MovieGenres)
                    .ThenInclude(mg => mg.Genre)
                .FirstOrDefault(m => m.Id == movieId));
}
