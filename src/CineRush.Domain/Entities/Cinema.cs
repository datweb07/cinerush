using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class Cinema : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public string City { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public string? Phone { get; private set; }
    public string? ImageUrl { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string OpeningHours { get; private set; } = "08:00 - 23:30";

    public ICollection<Auditorium> Auditoriums { get; private set; } = new List<Auditorium>();

    private Cinema() { }

    public Cinema(
        string name,
        string city,
        string address,
        bool isActive = true,
        string? phone = null,
        string? imageUrl = null,
        double? latitude = null,
        double? longitude = null,
        string? openingHours = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("CINEMA_NAME_REQUIRED", "Cinema name is required.");
        if (string.IsNullOrWhiteSpace(city))
            throw new DomainException("CINEMA_CITY_REQUIRED", "Cinema city is required.");

        Name = name.Trim();
        City = city.Trim();
        Address = address.Trim();
        IsActive = isActive;
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
        Latitude = latitude;
        Longitude = longitude;
        OpeningHours = string.IsNullOrWhiteSpace(openingHours) ? "08:00 - 23:30" : openingHours.Trim();
    }

    public void Update(string name, string city, string address, bool isActive, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("CINEMA_NAME_REQUIRED", "Cinema name is required.");

        Name = name.Trim();
        City = city.Trim();
        Address = address.Trim();
        IsActive = isActive;
        Touch(utcNow);
    }

    public void UpdateContactAndLocation(
        string? phone,
        string? imageUrl,
        double? latitude,
        double? longitude,
        string? openingHours,
        DateTimeOffset utcNow)
    {
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
        Latitude = latitude;
        Longitude = longitude;
        if (!string.IsNullOrWhiteSpace(openingHours))
            OpeningHours = openingHours.Trim();
        Touch(utcNow);
    }
}
