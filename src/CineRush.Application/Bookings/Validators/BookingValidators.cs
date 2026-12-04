using CineRush.Application.Bookings.DTOs;
using FluentValidation;

namespace CineRush.Application.Bookings.Validators;

public sealed class HoldSeatsRequestValidator : AbstractValidator<HoldSeatsRequest>
{
    public HoldSeatsRequestValidator()
    {
        RuleFor(x => x.ShowtimeSeatIds)
            .NotEmpty().WithMessage("At least one seat must be selected.")
            .Must(ids => ids.Count <= 8).WithMessage("You can hold at most 8 seats per transaction.");
    }
}

public sealed class ReleaseSeatsRequestValidator : AbstractValidator<ReleaseSeatsRequest>
{
    public ReleaseSeatsRequestValidator()
    {
        RuleFor(x => x.ShowtimeSeatIds)
            .NotEmpty().WithMessage("At least one seat must be specified to release.");
    }
}

public sealed class CreateBookingRequestValidator : AbstractValidator<CreateBookingRequest>
{
    public CreateBookingRequestValidator()
    {
        RuleFor(x => x.ShowtimeId)
            .NotEmpty().WithMessage("ShowtimeId is required.");

        RuleFor(x => x.ShowtimeSeatIds)
            .NotEmpty().WithMessage("At least one held seat is required.")
            .Must(ids => ids.Count <= 8).WithMessage("You can book at most 8 seats per booking.");

        RuleFor(x => x.VoucherCode)
            .MaximumLength(50).When(x => !string.IsNullOrWhiteSpace(x.VoucherCode));

        RuleForEach(x => x.FoodItems)
            .ChildRules(item =>
            {
                item.RuleFor(f => f.FoodItemId).NotEmpty();
                item.RuleFor(f => f.Quantity).InclusiveBetween(1, 20);
            })
            .When(x => x.FoodItems is not null);
    }
}
