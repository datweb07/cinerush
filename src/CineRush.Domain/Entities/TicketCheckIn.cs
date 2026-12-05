using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class TicketCheckIn : BaseEntity
{
    public Guid? TicketId { get; private set; }
    public Guid? ShowtimeId { get; private set; }
    public string TicketCode { get; private set; } = string.Empty;
    public Guid StaffUserId { get; private set; }
    public bool IsSuccess { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CheckedInAt { get; private set; }

    private TicketCheckIn() { }

    public TicketCheckIn(
        Guid? ticketId,
        Guid? showtimeId,
        string ticketCode,
        Guid staffUserId,
        bool isSuccess,
        string? failureReason,
        DateTimeOffset checkedInAt)
    {
        TicketId = ticketId;
        ShowtimeId = showtimeId;
        TicketCode = string.IsNullOrWhiteSpace(ticketCode) ? "UNKNOWN" : ticketCode.Trim();
        StaffUserId = staffUserId;
        IsSuccess = isSuccess;
        FailureReason = string.IsNullOrWhiteSpace(failureReason) ? null : failureReason.Trim();
        CheckedInAt = checkedInAt;
    }
}
