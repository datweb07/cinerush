namespace CineRush.Domain.Constants;

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Staff = "Staff";
    public const string Customer = "Customer";

    public static readonly string[] All = [Admin, Staff, Customer];
}

public static class AuthPolicies
{
    public const string RequireAdmin = "RequireAdmin";
    public const string RequireStaffOrAdmin = "RequireStaffOrAdmin";
    public const string RequireAuthenticated = "RequireAuthenticated";
}
