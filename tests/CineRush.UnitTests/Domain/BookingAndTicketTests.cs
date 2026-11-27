using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.UnitTests.Domain;

public class BookingAndTicketTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Booking_ConfirmBeforeExpiry_Succeeds()
    {
        var booking = new Booking("CR-2026-0001", Guid.NewGuid(), Guid.NewGuid(), 200_000m, 30_000m, Now.AddMinutes(8));

        booking.Confirm(Now.AddMinutes(3));

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(170_000m, booking.TotalAmount);
        Assert.Equal(Now.AddMinutes(3), booking.ConfirmedAt);
    }

    [Fact]
    public void Booking_ConfirmAfterExpiry_ThrowsDomainException()
    {
        var booking = new Booking("CR-2026-0002", Guid.NewGuid(), Guid.NewGuid(), 200_000m, 0m, Now.AddMinutes(8));

        var ex = Assert.Throws<DomainException>(() => booking.Confirm(Now.AddMinutes(10)));
        Assert.Equal("BOOKING_EXPIRED", ex.ErrorCode);
    }

    [Fact]
    public void Booking_CancelConfirmedWithinTwoHoursOfShowtime_ThrowsDomainException()
    {
        var booking = new Booking("CR-2026-0003", Guid.NewGuid(), Guid.NewGuid(), 150_000m, 0m, Now.AddMinutes(8));
        booking.Confirm(Now.AddMinutes(2));

        var showtimeStartsAt = Now.AddHours(1);
        var ex = Assert.Throws<DomainException>(() => booking.Cancel(Now.AddMinutes(10), showtimeStartsAt));
        Assert.Equal("CANCELLATION_WINDOW_CLOSED", ex.ErrorCode);
    }

    [Fact]
    public void Booking_CancelConfirmedWithEnoughNotice_Succeeds()
    {
        var booking = new Booking("CR-2026-0004", Guid.NewGuid(), Guid.NewGuid(), 150_000m, 0m, Now.AddMinutes(8));
        booking.Confirm(Now.AddMinutes(2));

        var showtimeStartsAt = Now.AddHours(5);
        booking.Cancel(Now.AddMinutes(10), showtimeStartsAt);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(Now.AddMinutes(10), booking.CancelledAt);
    }

    [Fact]
    public void Ticket_CheckInOnceSucceeds_SecondScanThrowsDomainException()
    {
        var ticket = new Ticket(Guid.NewGuid(), Guid.NewGuid(), "TKT-0001", "sha256-sample-hash");
        var staffId = Guid.NewGuid();

        ticket.CheckIn(staffId, Now);

        Assert.Equal(TicketStatus.CheckedIn, ticket.Status);
        Assert.Equal(staffId, ticket.CheckedInByUserId);
        Assert.Equal(Now, ticket.CheckedInAt);

        var ex = Assert.Throws<DomainException>(() => ticket.CheckIn(staffId, Now.AddMinutes(1)));
        Assert.Equal("TICKET_ALREADY_CHECKED_IN", ex.ErrorCode);
    }
}
