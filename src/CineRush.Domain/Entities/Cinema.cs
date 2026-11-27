using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class Cinema : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public string City { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public ICollection<Auditorium> Auditoriums { get; private set; } = new List<Auditorium>();

    private Cinema() { }

    public Cinema(string name, string city, string address, bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("CINEMA_NAME_REQUIRED", "Cinema name is required.");
        if (string.IsNullOrWhiteSpace(city))
            throw new DomainException("CINEMA_CITY_REQUIRED", "Cinema city is required.");

        Name = name.Trim();
        City = city.Trim();
        Address = address.Trim();
        IsActive = isActive;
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
}
