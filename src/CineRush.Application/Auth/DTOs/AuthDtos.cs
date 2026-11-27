namespace CineRush.Application.Auth.DTOs;

public sealed record RegisterRequest(
    string Email,
    string Password,
    string ConfirmPassword,
    string FullName);

public sealed record LoginRequest(
    string Email,
    string Password);

public sealed record RefreshTokenRequest(
    string RefreshToken);

public sealed record LogoutRequest(
    string RefreshToken);

public sealed record UserProfileDto(
    Guid Id,
    string Email,
    string FullName,
    IReadOnlyCollection<string> Roles);

public sealed record AuthTokenResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserProfileDto User);
