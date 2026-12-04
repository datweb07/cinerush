using CineRush.Domain.Common;
using CineRush.Domain.Entities;

namespace CineRush.UnitTests.Domain;

public sealed class FoodAndOrderItemTests
{
    [Fact]
    public void OrderFoodItem_ValidQuantity_ComputesLineTotal()
    {
        var item = new OrderFoodItem(Guid.NewGuid(), Guid.NewGuid(), "Combo Solo", 89_000m, 2);

        Assert.Equal("Combo Solo", item.ItemNameSnapshot);
        Assert.Equal(89_000m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(178_000m, item.LineTotal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(21)]
    public void OrderFoodItem_InvalidQuantity_ThrowsDomainException(int qty)
    {
        var ex = Assert.Throws<DomainException>(() =>
            new OrderFoodItem(Guid.NewGuid(), Guid.NewGuid(), "Combo Solo", 89_000m, qty));
        Assert.Equal("FOOD_QUANTITY_INVALID", ex.ErrorCode);
    }

    [Fact]
    public void FoodItem_NegativePrice_ThrowsDomainException()
    {
        var ex = Assert.Throws<DomainException>(() =>
            new FoodItem("Combo", "Desc", "Combo", -1000m));
        Assert.Equal("FOOD_PRICE_INVALID", ex.ErrorCode);
    }

    [Fact]
    public void Payment_UpdatePaymentMethod_UpdatesWhilePending_IgnoresAfterSucceeded()
    {
        var now = DateTimeOffset.UtcNow;
        var payment = new Payment(Guid.NewGuid(), "MockGateway", "TX-1", 100_000m, "VietQR");

        payment.UpdatePaymentMethod("CineRushPay", "MoMo", now);
        Assert.Equal("MoMo", payment.PaymentMethod);
        Assert.Equal("CineRushPay", payment.Provider);

        payment.MarkSucceeded(now);
        payment.UpdatePaymentMethod("VNPay", "VNPay", now.AddSeconds(5));
        Assert.Equal("MoMo", payment.PaymentMethod);
    }
}
