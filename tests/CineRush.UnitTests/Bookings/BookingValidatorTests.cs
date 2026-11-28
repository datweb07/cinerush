using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Validators;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.UnitTests.Bookings;

public class BookingValidatorTests
{
    [Fact]
    public void HoldSeatsValidator_EmptyOrTooManySeats_Fails()
    {
        var validator = new HoldSeatsRequestValidator();

        Assert.False(validator.Validate(new HoldSeatsRequest(Array.Empty<Guid>())).IsValid);

        var nineSeats = Enumerable.Range(0, 9).Select(_ => Guid.NewGuid()).ToArray();
        Assert.False(validator.Validate(new HoldSeatsRequest(nineSeats)).IsValid);

        var twoSeats = new[] { Guid.NewGuid(), Guid.NewGuid() };
        Assert.True(validator.Validate(new HoldSeatsRequest(twoSeats)).IsValid);
    }

    [Fact]
    public void CreateBookingValidator_ValidatesShowtimeAndSeats()
    {
        var validator = new CreateBookingRequestValidator();

        var invalid = new CreateBookingRequest(Guid.Empty, Array.Empty<Guid>(), null);
        Assert.False(validator.Validate(invalid).IsValid);

        var valid = new CreateBookingRequest(Guid.NewGuid(), [Guid.NewGuid()], "WELCOME20");
        Assert.True(validator.Validate(valid).IsValid);
    }

    [Fact]
    public void Showtime_CalculateSeatPrice_AppliesVipAndCoupleMultipliers()
    {
        var now = DateTimeOffset.UtcNow;
        var showtime = new Showtime(Guid.NewGuid(), Guid.NewGuid(), now.AddHours(3), now.AddHours(5), 100_000m);

        Assert.Equal(100_000m, showtime.CalculateSeatPrice(SeatType.Standard));
        Assert.Equal(125_000m, showtime.CalculateSeatPrice(SeatType.Vip));
        Assert.Equal(210_000m, showtime.CalculateSeatPrice(SeatType.Couple));
    }
}
