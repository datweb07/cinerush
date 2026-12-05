using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class UserVoucher : BaseEntity
{
    public Guid UserId { get; private set; }
    public Guid VoucherId { get; private set; }
    public Voucher Voucher { get; private set; } = null!;
    public DateTimeOffset ClaimedAt { get; private set; }
    public DateTimeOffset? RedeemedAt { get; private set; }
    public Guid? BookingId { get; private set; }

    private UserVoucher() { }

    public UserVoucher(Guid userId, Guid voucherId, DateTimeOffset claimedAt)
    {
        if (userId == Guid.Empty)
            throw new DomainException("USER_VOUCHER_USER_REQUIRED", "User is required.");
        if (voucherId == Guid.Empty)
            throw new DomainException("USER_VOUCHER_VOUCHER_REQUIRED", "Voucher is required.");

        UserId = userId;
        VoucherId = voucherId;
        ClaimedAt = claimedAt;
    }

    public bool IsRedeemed => RedeemedAt.HasValue;

    public void MarkRedeemed(Guid bookingId, DateTimeOffset utcNow)
    {
        if (RedeemedAt.HasValue)
            return;

        RedeemedAt = utcNow;
        BookingId = bookingId;
        Touch(utcNow);
    }
}
