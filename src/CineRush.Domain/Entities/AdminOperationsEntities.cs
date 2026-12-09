using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class SeatBlock : BaseEntity
{
    public Guid ShowtimeId { get; private set; }
    public Guid ShowtimeSeatId { get; private set; }
    public string Reason { get; private set; } = "Maintenance";
    public string? Notes { get; private set; }
    public Guid? BlockedByUserId { get; private set; }
    public bool IsActive { get; private set; } = true;

    private SeatBlock() { }

    public SeatBlock(Guid showtimeId, Guid showtimeSeatId, string reason, string? notes, Guid? blockedByUserId)
    {
        if (showtimeId == Guid.Empty || showtimeSeatId == Guid.Empty)
            throw new DomainException("SEAT_BLOCK_INVALID", "Thông tin suất chiếu hoặc ghế không hợp lệ.");

        ShowtimeId = showtimeId;
        ShowtimeSeatId = showtimeSeatId;
        Reason = string.IsNullOrWhiteSpace(reason) ? "Maintenance" : reason.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        BlockedByUserId = blockedByUserId;
        IsActive = true;
    }

    public void Release(DateTimeOffset utcNow)
    {
        IsActive = false;
        Touch(utcNow);
    }
}

public class CashShift : BaseEntity
{
    public Guid CinemaId { get; private set; }
    public Guid StaffUserId { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public decimal OpeningCash { get; private set; }
    public decimal ExpectedCash { get; private set; }
    public decimal? ActualCash { get; private set; }
    public decimal? Variance { get; private set; }
    public decimal CardAndTransferTotal { get; private set; }
    public decimal WalletTotal { get; private set; }
    public string Status { get; private set; } = "Open";
    public string? Notes { get; private set; }

    private CashShift() { }

    public CashShift(Guid cinemaId, Guid staffUserId, decimal openingCash, DateTimeOffset openedAt)
    {
        if (openingCash < 0)
            throw new DomainException("SHIFT_CASH_INVALID", "Tiền mặt đầu ca không được âm.");

        CinemaId = cinemaId;
        StaffUserId = staffUserId;
        OpeningCash = openingCash;
        ExpectedCash = openingCash;
        OpenedAt = openedAt;
        Status = "Open";
    }

    public void RecordSale(decimal cashAmount, decimal cardOrTransferAmount, decimal walletAmount, DateTimeOffset utcNow)
    {
        if (Status != "Open")
            throw new DomainException("SHIFT_CLOSED", "Ca làm việc đã đóng, không thể ghi nhận giao dịch.");

        ExpectedCash += cashAmount;
        CardAndTransferTotal += cardOrTransferAmount;
        WalletTotal += walletAmount;
        Touch(utcNow);
    }

    public void Close(decimal actualCash, string? notes, DateTimeOffset closedAt)
    {
        if (Status == "Closed")
            throw new DomainException("SHIFT_ALREADY_CLOSED", "Ca làm việc này đã được đóng và đối soát.");
        if (actualCash < 0)
            throw new DomainException("SHIFT_CASH_INVALID", "Tiền mặt kiểm đếm thực tế không được âm.");

        ActualCash = actualCash;
        Variance = actualCash - ExpectedCash;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ClosedAt = closedAt;
        Status = "Closed";
        Touch(closedAt);
    }
}

public class CinemaStaffAssignment : BaseEntity
{
    public Guid UserId { get; private set; }
    public Guid CinemaId { get; private set; }
    public string RoleScope { get; private set; } = "CinemaManager";

    private CinemaStaffAssignment() { }

    public CinemaStaffAssignment(Guid userId, Guid cinemaId, string roleScope = "CinemaManager")
    {
        if (userId == Guid.Empty || cinemaId == Guid.Empty)
            throw new DomainException("ASSIGNMENT_INVALID", "Thông tin nhân sự hoặc rạp không hợp lệ.");

        UserId = userId;
        CinemaId = cinemaId;
        RoleScope = string.IsNullOrWhiteSpace(roleScope) ? "CinemaManager" : roleScope.Trim();
    }
}
