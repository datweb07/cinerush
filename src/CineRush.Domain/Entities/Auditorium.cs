using System.Text.Json;
using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class Auditorium : BaseEntity
{
    public static readonly string[] AllowedExperiences = ["Standard", "IMAX", "Dolby", "4DX", "GoldClass"];

    public Guid CinemaId { get; private set; }
    public Cinema Cinema { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;
    public int TotalRows { get; private set; }
    public int TotalCols { get; private set; }

    // Additive 3D room geometry columns (nullable/default so existing DB records derive sensible fallbacks)
    public double? ScreenWidthM { get; private set; }
    public double? ScreenHeightM { get; private set; }
    public double? ScreenCurvature { get; private set; }
    public double? ScreenDistanceM { get; private set; }
    public double? RowPitchM { get; private set; }
    public double? SeatPitchM { get; private set; }
    public double? RiserHeightM { get; private set; }
    public string? AisleAfterColumns { get; private set; }
    public string Experience { get; private set; } = "Standard";
    public int LayoutVersion { get; private set; } = 1;

    public ICollection<Seat> Seats { get; private set; } = new List<Seat>();
    public ICollection<Showtime> Showtimes { get; private set; } = new List<Showtime>();

    private Auditorium() { }

    public Auditorium(Guid cinemaId, string name, int totalRows, int totalCols)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("AUDITORIUM_NAME_REQUIRED", "Auditorium name is required.");
        if (totalRows <= 0 || totalCols <= 0)
            throw new DomainException("AUDITORIUM_DIMENSIONS_INVALID", "Rows and columns must be greater than zero.");

        CinemaId = cinemaId;
        Name = name.Trim();
        TotalRows = totalRows;
        TotalCols = totalCols;
        Experience = "Standard";
        LayoutVersion = 1;
    }

    public void UpdateGeometry(
        string? experience,
        double? screenWidthM,
        double? screenHeightM,
        double? screenCurvature,
        double? screenDistanceM,
        double? rowPitchM,
        double? seatPitchM,
        double? riserHeightM,
        IReadOnlyCollection<int>? aisleAfterColumns,
        DateTimeOffset utcNow)
    {
        var normalizedExp = string.IsNullOrWhiteSpace(experience) ? "Standard" : experience.Trim();
        if (!AllowedExperiences.Contains(normalizedExp, StringComparer.OrdinalIgnoreCase))
            throw new DomainException("AUDITORIUM_EXPERIENCE_INVALID", $"Unsupported experience '{normalizedExp}'.");

        if (screenWidthM.HasValue && (screenWidthM.Value < 3.0 || screenWidthM.Value > 30.0))
            throw new DomainException("AUDITORIUM_GEOMETRY_INVALID", "Chiều rộng màn hình phải từ 3m đến 30m.");
        if (screenHeightM.HasValue && (screenHeightM.Value < 1.8 || screenHeightM.Value > 20.0))
            throw new DomainException("AUDITORIUM_GEOMETRY_INVALID", "Chiều cao màn hình phải từ 1.8m đến 20m.");
        if (screenCurvature.HasValue && (screenCurvature.Value < 0.0 || screenCurvature.Value > 0.5))
            throw new DomainException("AUDITORIUM_GEOMETRY_INVALID", "Độ cong màn hình phải từ 0 đến 0.5.");
        if (screenDistanceM.HasValue && (screenDistanceM.Value < 2.0 || screenDistanceM.Value > 15.0))
            throw new DomainException("AUDITORIUM_GEOMETRY_INVALID", "Khoảng cách tới màn hình phải từ 2m đến 15m.");
        if (rowPitchM.HasValue && (rowPitchM.Value < 0.8 || rowPitchM.Value > 2.2))
            throw new DomainException("AUDITORIUM_GEOMETRY_INVALID", "Khoảng cách giữa các hàng phải từ 0.8m đến 2.2m.");
        if (seatPitchM.HasValue && (seatPitchM.Value < 0.45 || seatPitchM.Value > 1.2))
            throw new DomainException("AUDITORIUM_GEOMETRY_INVALID", "Khoảng cách giữa các ghế phải từ 0.45m đến 1.2m.");
        if (riserHeightM.HasValue && (riserHeightM.Value < 0.0 || riserHeightM.Value > 0.8))
            throw new DomainException("AUDITORIUM_GEOMETRY_INVALID", "Độ dốc bậc mỗi hàng phải từ 0m đến 0.8m.");

        string? serializedAisles = null;
        if (aisleAfterColumns is { Count: > 0 })
        {
            var distinct = aisleAfterColumns.Distinct().OrderBy(c => c).ToArray();
            if (distinct.Any(c => c < 1 || c >= TotalCols))
                throw new DomainException("AUDITORIUM_AISLE_INVALID", $"Chỉ số cột lối đi phải nằm trong khoảng 1..{TotalCols - 1}.");
            serializedAisles = JsonSerializer.Serialize(distinct);
        }

        Experience = AllowedExperiences.First(e => string.Equals(e, normalizedExp, StringComparison.OrdinalIgnoreCase));
        ScreenWidthM = screenWidthM;
        ScreenHeightM = screenHeightM;
        ScreenCurvature = screenCurvature;
        ScreenDistanceM = screenDistanceM;
        RowPitchM = rowPitchM;
        SeatPitchM = seatPitchM;
        RiserHeightM = riserHeightM;
        AisleAfterColumns = serializedAisles;
        LayoutVersion++;
        Touch(utcNow);
    }

    public void BumpLayoutVersion(DateTimeOffset utcNow)
    {
        LayoutVersion++;
        Touch(utcNow);
    }

    public int[] ParseAisleAfterColumns()
    {
        if (string.IsNullOrWhiteSpace(AisleAfterColumns))
            return [];

        try
        {
            var parsed = JsonSerializer.Deserialize<int[]>(AisleAfterColumns);
            return parsed?.Where(c => c >= 1 && c < TotalCols).Distinct().OrderBy(c => c).ToArray() ?? [];
        }
        catch
        {
            return [];
        }
    }
}
