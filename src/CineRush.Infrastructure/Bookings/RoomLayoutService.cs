using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Bookings;

public sealed class RoomLayoutService : IRoomLayoutService
{
    private static readonly TimeSpan LayoutCacheTtl = TimeSpan.FromMinutes(15);

    private readonly CineRushDbContext _db;
    private readonly ICacheService _cache;

    public RoomLayoutService(CineRushDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<RoomLayoutDto> GetShowtimeRoomLayoutAsync(
        Guid showtimeId,
        CancellationToken cancellationToken = default)
    {
        // Resolve lightweight auditorium + layoutVersion metadata first for versioned cache key
        var meta = await _db.Showtimes
            .AsNoTracking()
            .Where(s => s.Id == showtimeId)
            .Select(s => new
            {
                s.Id,
                s.AuditoriumId,
                s.Auditorium.LayoutVersion,
                s.Movie.BackdropUrl,
                s.Movie.PosterUrl
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("SHOWTIME_NOT_FOUND", "Không tìm thấy suất chiếu.");

        var cacheKey = $"cinerush:room-layout:sh:{meta.Id:N}:aud:{meta.AuditoriumId:N}:v{meta.LayoutVersion}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => BuildLayoutAsync(meta.Id, meta.BackdropUrl, meta.PosterUrl, ct),
            LayoutCacheTtl,
            cancellationToken);
    }

    private async Task<RoomLayoutDto> BuildLayoutAsync(
        Guid showtimeId,
        string? backdropUrl,
        string? posterUrl,
        CancellationToken cancellationToken)
    {
        var showtime = await _db.Showtimes
            .AsNoTracking()
            .Include(s => s.Auditorium)
                .ThenInclude(a => a.Cinema)
            .Include(s => s.ShowtimeSeats)
                .ThenInclude(ss => ss.Seat)
            .FirstOrDefaultAsync(s => s.Id == showtimeId, cancellationToken)
            ?? throw new DomainException("SHOWTIME_NOT_FOUND", "Không tìm thấy suất chiếu.");

        var aud = showtime.Auditorium;
        var resolved = AuditoriumGeometryResolver.Resolve(aud);

        var rowLabels = showtime.ShowtimeSeats
            .Select(ss => ss.Seat.RowLabel)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var rowIndexMap = rowLabels
            .Select((label, idx) => new { label, idx })
            .ToDictionary(x => x.label, x => x.idx, StringComparer.OrdinalIgnoreCase);

        var seatDtos = showtime.ShowtimeSeats
            .OrderBy(ss => ss.Seat.RowLabel)
            .ThenBy(ss => ss.Seat.ColNumber)
            .Select(ss =>
            {
                var rowIdx = rowIndexMap.TryGetValue(ss.Seat.RowLabel, out var idx) ? idx : 0;
                var (x, y, z, widthM) = AuditoriumGeometryResolver.ComputeSeatPosition(
                    rowIdx,
                    ss.Seat.ColNumber,
                    aud.TotalCols,
                    ss.Seat.SeatType,
                    resolved);

                return new RoomSeatGeometryDto(
                    ss.Id,
                    ss.SeatId,
                    ss.Seat.RowLabel,
                    rowIdx,
                    ss.Seat.ColNumber,
                    ss.Seat.SeatCode,
                    ss.Seat.SeatType,
                    ss.Seat.IsAccessible,
                    x,
                    y,
                    z,
                    widthM);
            })
            .ToArray();

        var totalColsSpan = Math.Max(1, aud.TotalCols) * resolved.SeatPitchM +
                            resolved.AisleAfterColumns.Length * AuditoriumGeometryResolver.DefaultAisleWidthM;
        var roomWidthM = Math.Round(Math.Max(resolved.ScreenWidthM + 2.4, totalColsSpan + 2.6), 2);
        var roomDepthM = Math.Round(resolved.ScreenDistanceM + Math.Max(1, aud.TotalRows) * resolved.RowPitchM + 2.8, 2);
        var topRowElevation = Math.Max(0, aud.TotalRows - 1) * resolved.RiserHeightM;
        var screenBottomM = Math.Round(Math.Max(1.0, topRowElevation * 0.25 + 0.9), 2);
        var roomHeightM = Math.Round(Math.Max(screenBottomM + resolved.ScreenHeightM + 1.4, topRowElevation + 3.4), 2);

        var screenDto = new RoomScreenGeometryDto(
            resolved.ScreenWidthM,
            resolved.ScreenHeightM,
            resolved.ScreenCurvature,
            resolved.ScreenDistanceM,
            screenBottomM,
            Math.Round(resolved.ScreenWidthM / Math.Max(0.1, resolved.ScreenHeightM), 2));

        return new RoomLayoutDto(
            showtime.Id,
            aud.Id,
            aud.Name,
            aud.Cinema.Name,
            resolved.Experience,
            aud.LayoutVersion,
            aud.TotalRows,
            aud.TotalCols,
            resolved.RowPitchM,
            resolved.SeatPitchM,
            resolved.RiserHeightM,
            AuditoriumGeometryResolver.DefaultEyeHeightM,
            roomWidthM,
            roomDepthM,
            roomHeightM,
            resolved.AisleAfterColumns,
            screenDto,
            backdropUrl,
            posterUrl,
            seatDtos);
    }
}
