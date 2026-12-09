using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class CinemaFoodInventory : BaseEntity
{
    public Guid CinemaId { get; private set; }
    public Cinema Cinema { get; private set; } = null!;

    public Guid FoodItemId { get; private set; }
    public FoodItem FoodItem { get; private set; } = null!;

    public int StockQuantity { get; private set; }
    public bool IsAvailable { get; private set; } = true;

    private CinemaFoodInventory() { }

    public CinemaFoodInventory(Guid cinemaId, Guid foodItemId, int stockQuantity, bool isAvailable = true)
    {
        if (stockQuantity < 0)
            throw new DomainException("INVENTORY_INVALID", "Số lượng tồn kho không được âm.");

        CinemaId = cinemaId;
        FoodItemId = foodItemId;
        StockQuantity = stockQuantity;
        IsAvailable = isAvailable;
    }

    public void DecrementStock(int quantity, DateTimeOffset utcNow)
    {
        if (quantity <= 0)
            throw new DomainException("INVENTORY_QTY_INVALID", "Số lượng phải lớn hơn 0.");
        if (!IsAvailable || StockQuantity < quantity)
            throw new DomainException("FOOD_OUT_OF_STOCK", $"Món bắp nước không đủ tồn kho tại rạp này (còn {StockQuantity}).");

        StockQuantity -= quantity;
        Touch(utcNow);
    }

    public void RestoreStock(int quantity, DateTimeOffset utcNow)
    {
        if (quantity <= 0) return;
        StockQuantity += quantity;
        Touch(utcNow);
    }
}

public class BirthdayReward : BaseEntity
{
    public Guid UserId { get; private set; }
    public int RewardYear { get; private set; }
    public Guid VoucherId { get; private set; }
    public string VoucherCode { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; private set; }

    private BirthdayReward() { }

    public BirthdayReward(Guid userId, int rewardYear, Guid voucherId, string voucherCode, DateTimeOffset issuedAt)
    {
        UserId = userId;
        RewardYear = rewardYear;
        VoucherId = voucherId;
        VoucherCode = voucherCode.Trim().ToUpperInvariant();
        IssuedAt = issuedAt;
    }
}
