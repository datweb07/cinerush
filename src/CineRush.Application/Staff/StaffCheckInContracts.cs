using CineRush.Domain.Enums;

namespace CineRush.Application.Staff;

public sealed record CheckInTicketRequest(string QrPayloadOrCode);

public sealed record TicketCheckInResultDto(
    Guid TicketId,
    string TicketCode,
    string BookingCode,
    string MovieTitle,
    string CinemaName,
    string AuditoriumName,
    DateTimeOffset ShowtimeStartsAt,
    string SeatCode,
    string CustomerName,
    TicketStatus Status,
    DateTimeOffset CheckedInAt);

public interface ITicketCheckInService
{
    Task<TicketCheckInResultDto> CheckInAsync(
        CheckInTicketRequest request,
        Guid staffUserId,
        CancellationToken cancellationToken = default);
}
