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

    public string SeatCode => $"{RowLabel}{ColNumber}";

    private Seat() { }

    public Seat(Guid auditoriumId, string rowLabel, int colNumber, SeatType seatType = SeatType.Standard, bool isActive = true)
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
    }

    public void Update(SeatType seatType, bool isActive, DateTimeOffset utcNow)
    {
        SeatType = seatType;
        IsActive = isActive;
        Touch(utcNow);
    }
}
