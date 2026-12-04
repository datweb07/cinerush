using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class FoodItem : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string Category { get; private set; } = "Combo";
    public decimal Price { get; private set; }
    public string? ImageUrl { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    private FoodItem() { }

    public FoodItem(
        string name,
        string description,
        string category,
        decimal price,
        string? imageUrl = null,
        int sortOrder = 0,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("FOOD_NAME_REQUIRED", "Food item name is required.");
        if (price < 0)
            throw new DomainException("FOOD_PRICE_INVALID", "Food item price cannot be negative.");

        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
        Category = string.IsNullOrWhiteSpace(category) ? "Combo" : category.Trim();
        Price = price;
        ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    public void Update(
        string name,
        string description,
        string category,
        decimal price,
        string? imageUrl,
        int sortOrder,
        bool isActive,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("FOOD_NAME_REQUIRED", "Food item name is required.");
        if (price < 0)
            throw new DomainException("FOOD_PRICE_INVALID", "Food item price cannot be negative.");

        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
        Category = string.IsNullOrWhiteSpace(category) ? "Combo" : category.Trim();
        Price = price;
        ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
        SortOrder = sortOrder;
        IsActive = isActive;
        Touch(utcNow);
    }
}
