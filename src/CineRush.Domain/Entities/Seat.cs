using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class Seat : BaseEntity
{
    public Guid AuditoriumId { get; private set; }
    public Auditorium Auditorium { get; private set; } = null!;

    public string RowLabel { get; private set; } = string.Empty;
    public int ColNumber { get; private set; }
    public SeatType SeatType { get; private set; }
    public bool IsActive { get; private set; } = true;
    public bool IsAccessible { get; private set; } = false;

    public string SeatCode => $"{RowLabel}{ColNumber}";

    private Seat() { }

    public Seat(
        Guid auditoriumId,
        string rowLabel,
        int colNumber,
        SeatType seatType = SeatType.Standard,
        bool isActive = true,
        bool isAccessible = false)
    {
        if (string.IsNullOrWhiteSpace(rowLabel))
            throw new DomainException("SEAT_ROW_REQUIRED", "Seat row label is required.");
        if (colNumber <= 0)
            throw new DomainException("SEAT_COL_INVALID", "Seat column number must be greater than zero.");

        AuditoriumId = auditoriumId;
        RowLabel = rowLabel.Trim().ToUpperInvariant();
        ColNumber = colNumber;
        SeatType = seatType;
        IsActive = isActive;
        IsAccessible = isAccessible;
    }

    public void Update(SeatType seatType, bool isActive, DateTimeOffset utcNow, bool isAccessible = false)
    {
        SeatType = seatType;
        IsActive = isActive;
        IsAccessible = isAccessible;
        Touch(utcNow);
    }
}
