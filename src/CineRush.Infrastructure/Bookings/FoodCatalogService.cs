using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Bookings;

public sealed class FoodCatalogService : IFoodCatalogService
{
    private const string FoodNamespace = "food";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(2);

    private readonly CineRushDbContext _db;
    private readonly ICacheService _cache;

    public FoodCatalogService(CineRushDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<IReadOnlyCollection<FoodItemDto>> GetActiveFoodItemsAsync(CancellationToken cancellationToken = default)
    {
        var version = await _cache.GetNamespaceVersionAsync(FoodNamespace, cancellationToken);
        var cacheKey = $"cinerush:food:v{version}:active";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            async ct => (IReadOnlyCollection<FoodItemDto>)await _db.FoodItems
                .AsNoTracking()
                .Where(f => f.IsActive)
                .OrderBy(f => f.SortOrder)
                .ThenBy(f => f.Name)
                .Select(f => new FoodItemDto(
                    f.Id,
                    f.Name,
                    f.Description,
                    f.Category,
                    f.Price,
                    f.ImageUrl))
                .ToListAsync(ct),
            CacheTtl,
            cancellationToken);
    }
}
