using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class Ticket : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Booking Booking { get; private set; } = null!;

    public Guid ShowtimeSeatId { get; private set; }
    public ShowtimeSeat ShowtimeSeat { get; private set; } = null!;

    public string TicketCode { get; private set; } = string.Empty;
    public string QrPayloadHash { get; private set; } = string.Empty;
    public string? QrImageUrl { get; private set; }
    public string? QrImagePublicId { get; private set; }

    public TicketStatus Status { get; private set; } = TicketStatus.Issued;
    public DateTimeOffset? CheckedInAt { get; private set; }
    public Guid? CheckedInByUserId { get; private set; }

    // Additive Phase 5 ticket category & ID-check metadata
    public string? TicketCategoryCode { get; private set; }
    public bool RequiresIdCheck { get; private set; }

    private Ticket() { }

    public Ticket(
        Guid bookingId,
        Guid showtimeSeatId,
        string ticketCode,
        string qrPayloadHash,
        string? qrImageUrl = null,
        string? qrImagePublicId = null,
        string? ticketCategoryCode = null,
        bool requiresIdCheck = false)
    {
        if (string.IsNullOrWhiteSpace(ticketCode))
            throw new DomainException("TICKET_CODE_REQUIRED", "Ticket code is required.");
        if (string.IsNullOrWhiteSpace(qrPayloadHash))
            throw new DomainException("TICKET_QR_HASH_REQUIRED", "QR payload hash is required.");

        BookingId = bookingId;
        ShowtimeSeatId = showtimeSeatId;
        TicketCode = ticketCode.Trim().ToUpperInvariant();
        QrPayloadHash = qrPayloadHash.Trim();
        QrImageUrl = qrImageUrl;
        QrImagePublicId = qrImagePublicId;
        TicketCategoryCode = string.IsNullOrWhiteSpace(ticketCategoryCode) ? "ADULT" : ticketCategoryCode.Trim().ToUpperInvariant();
        RequiresIdCheck = requiresIdCheck;
        Status = TicketStatus.Issued;
    }

    public void AttachQrImage(string qrImageUrl, string? qrImagePublicId, DateTimeOffset utcNow)
    {
        QrImageUrl = qrImageUrl;
        QrImagePublicId = qrImagePublicId;
        Touch(utcNow);
    }

    public void CheckIn(Guid staffUserId, DateTimeOffset utcNow)
    {
        if (Status == TicketStatus.CheckedIn)
            throw new DomainException("TICKET_ALREADY_CHECKED_IN", "Ticket has already been scanned and checked in.");
        if (Status == TicketStatus.Cancelled)
            throw new DomainException("TICKET_CANCELLED", "Cannot check in a cancelled ticket.");

        Status = TicketStatus.CheckedIn;
        CheckedInAt = utcNow;
        CheckedInByUserId = staffUserId;
        Touch(utcNow);
    }

    public void Cancel(DateTimeOffset utcNow)
    {
        if (Status == TicketStatus.CheckedIn)
            throw new DomainException("TICKET_ALREADY_CHECKED_IN", "Cannot cancel a ticket that was already checked in.");

        Status = TicketStatus.Cancelled;
        Touch(utcNow);
    }
}
