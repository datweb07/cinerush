using Microsoft.AspNetCore.Identity;

namespace CineRush.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? AvatarPublicId { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public int LoyaltyPoints { get; set; }
    public int LifetimeLoyaltyPoints { get; set; }
    public Guid? MembershipTierId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
