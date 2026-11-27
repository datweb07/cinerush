namespace CineRush.Domain.Enums;

public enum MovieStatus
{
    ComingSoon = 0,
    NowShowing = 1,
    Archived = 2
}

public enum SeatType
{
    Standard = 0,
    Vip = 1,
    Couple = 2
}

public enum ShowtimeStatus
{
    Scheduled = 0,
    Cancelled = 1,
    Completed = 2
}

public enum ShowtimeSeatStatus
{
    Available = 0,
    Held = 1,
    Sold = 2
}

public enum BookingStatus
{
    Pending = 0,
    Confirmed = 1,
    Cancelled = 2,
    Expired = 3
}

public enum PaymentStatus
{
    Pending = 0,
    Succeeded = 1,
    Failed = 2,
    Refunded = 3
}

public enum TicketStatus
{
    Issued = 0,
    CheckedIn = 1,
    Cancelled = 2
}

public enum DiscountType
{
    Percentage = 0,
    FixedAmount = 1
}
