using CineRush.Application.Bookings.DTOs;

namespace CineRush.Infrastructure.Bookings;

public sealed class BookingOptions
{
    public const string SectionName = "Booking";

    public SeatLockStrategy DefaultLockStrategy { get; set; } = SeatLockStrategy.OptimisticConcurrency;
    public int HoldDurationMinutes { get; set; } = 8;
    public int CancellationNoticeHours { get; set; } = 2;
    public int SweeperIntervalSeconds { get; set; } = 15;
    public string MockWebhookSecret { get; set; } = "CineRush_Local_Dev_Mock_Webhook_Secret_2026!";
}
