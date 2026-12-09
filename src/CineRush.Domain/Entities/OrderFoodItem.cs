using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class OrderFoodItem : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Booking Booking { get; private set; } = null!;

    public Guid FoodItemId { get; private set; }
    public FoodItem FoodItem { get; private set; } = null!;

    public string ItemNameSnapshot { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public decimal LineTotal { get; private set; }
    public string? PickupCode { get; private set; }
    public string? PickupNote { get; private set; }

    private OrderFoodItem() { }

    public OrderFoodItem(
        Guid bookingId,
        Guid foodItemId,
        string itemNameSnapshot,
        decimal unitPrice,
        int quantity,
        string? pickupCode = null,
        string? pickupNote = null)
    {
        if (quantity <= 0 || quantity > 20)
            throw new DomainException("FOOD_QUANTITY_INVALID", "Food item quantity must be between 1 and 20.");
        if (unitPrice < 0)
            throw new DomainException("FOOD_PRICE_INVALID", "Unit price cannot be negative.");

        BookingId = bookingId;
        FoodItemId = foodItemId;
        ItemNameSnapshot = itemNameSnapshot.Trim();
        UnitPrice = unitPrice;
        Quantity = quantity;
        LineTotal = unitPrice * quantity;
        PickupCode = string.IsNullOrWhiteSpace(pickupCode) ? null : pickupCode.Trim().ToUpperInvariant();
        PickupNote = string.IsNullOrWhiteSpace(pickupNote) ? null : pickupNote.Trim();
    }
}
