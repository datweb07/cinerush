using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.Application.Bookings.DTOs;

public sealed record RoomScreenGeometryDto(
    double WidthM,
    double HeightM,
    double Curvature,
    double DistanceM,
    double BottomElevationM,
    double AspectRatio);

public sealed record RoomSeatGeometryDto(
    Guid ShowtimeSeatId,
    Guid SeatId,
    string RowLabel,
    int RowIndex,
    int ColNumber,
    string SeatCode,
    SeatType SeatType,
    bool IsAccessible,
    double X,
    double Y,
    double Z,
    double WidthM);

public sealed record RoomLayoutDto(
    Guid ShowtimeId,
    Guid AuditoriumId,
    string AuditoriumName,
    string CinemaName,
    string Experience,
    int LayoutVersion,
    int TotalRows,
    int TotalCols,
    double RowPitchM,
    double SeatPitchM,
    double RiserHeightM,
    double EyeHeightM,
    double RoomWidthM,
    double RoomDepthM,
    double RoomHeightM,
    IReadOnlyCollection<int> AisleAfterColumns,
    RoomScreenGeometryDto Screen,
    string? MovieBackdropUrl,
    string? MoviePosterUrl,
    IReadOnlyCollection<RoomSeatGeometryDto> Seats);

public interface IRoomLayoutService
{
    Task<RoomLayoutDto> GetShowtimeRoomLayoutAsync(
        Guid showtimeId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Pure geometry resolver deriving realistic 3D cinema room dimensions (in meters)
/// from Auditorium metadata with sensible fallbacks when nullable geometry columns are unset.
/// Coordinate system: Screen sits at z = 0 facing +z; rows step back along +z and climb along +y.
/// </summary>
public static class AuditoriumGeometryResolver
{
    public const double DefaultEyeHeightM = 1.12;
    public const double DefaultAisleWidthM = 1.1;

    public sealed record ResolvedParameters(
        string Experience,
        double ScreenWidthM,
        double ScreenHeightM,
        double ScreenCurvature,
        double ScreenDistanceM,
        double RowPitchM,
        double SeatPitchM,
        double RiserHeightM,
        int[] AisleAfterColumns);

    public static ResolvedParameters Resolve(Auditorium auditorium)
    {
        var rows = Math.Max(1, auditorium.TotalRows);
        var cols = Math.Max(1, auditorium.TotalCols);
        var exp = string.IsNullOrWhiteSpace(auditorium.Experience) ? "Standard" : auditorium.Experience;
        var isImax = string.Equals(exp, "IMAX", StringComparison.OrdinalIgnoreCase);
        var isDolby = string.Equals(exp, "Dolby", StringComparison.OrdinalIgnoreCase);

        var seatPitch = auditorium.SeatPitchM ?? (isImax || isDolby ? 0.62 : 0.58);
        var rowPitch = auditorium.RowPitchM ?? (isImax ? 1.15 : isDolby ? 1.10 : 1.02);
        var riserHeight = auditorium.RiserHeightM ?? (isImax ? 0.40 : isDolby ? 0.34 : 0.26);

        var aisles = auditorium.ParseAisleAfterColumns();
        if (aisles.Length == 0 && cols >= 8)
        {
            aisles = cols >= 12 ? [3, cols - 3] : [cols / 2];
        }

        var seatingWidth = cols * seatPitch + aisles.Length * DefaultAisleWidthM;
        var derivedScreenWidth = Math.Clamp(seatingWidth * (isImax ? 1.35 : 1.15), 7.5, 22.0);
        var screenWidth = auditorium.ScreenWidthM ?? Math.Round(derivedScreenWidth, 2);

        var aspect = isImax ? 1.90 : 2.39;
        var screenHeight = auditorium.ScreenHeightM ?? Math.Round(Math.Clamp(screenWidth / aspect, 3.2, 12.0), 2);
        var curvature = auditorium.ScreenCurvature ?? (isImax ? 0.16 : isDolby ? 0.08 : 0.0);
        var distance = auditorium.ScreenDistanceM ?? Math.Round(Math.Clamp(screenWidth * 0.34, 3.2, 6.5), 2);

        return new ResolvedParameters(
            exp,
            screenWidth,
            screenHeight,
            curvature,
            distance,
            rowPitch,
            seatPitch,
            riserHeight,
            aisles);
    }

    public static (double X, double Y, double Z, double WidthM) ComputeSeatPosition(
        int rowIndex,
        int colNumber,
        int totalCols,
        SeatType seatType,
        ResolvedParameters p)
    {
        var aisleSet = p.AisleAfterColumns;
        var totalSpan = (totalCols - 1) * p.SeatPitchM + aisleSet.Length * DefaultAisleWidthM;
        var aislesBefore = aisleSet.Count(a => a < colNumber);
        var x = -totalSpan / 2.0 + (colNumber - 1) * p.SeatPitchM + aislesBefore * DefaultAisleWidthM;
        var y = rowIndex * p.RiserHeightM;
        var z = p.ScreenDistanceM + rowIndex * p.RowPitchM;
        var width = seatType == SeatType.Couple ? p.SeatPitchM * 1.75 : seatType == SeatType.Vip ? p.SeatPitchM * 1.06 : p.SeatPitchM * 0.92;
        return (Math.Round(x, 3), Math.Round(y, 3), Math.Round(z, 3), Math.Round(width, 3));
    }
}
