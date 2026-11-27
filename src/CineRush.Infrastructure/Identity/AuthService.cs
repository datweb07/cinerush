using CineRush.Application.Auth.DTOs;
using CineRush.Application.Auth.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Constants;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.Identity;

public sealed class AuthService : IAuthService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly CineRushDbContext _db;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<RegisterRequest> _registerValidator;
    private readonly IValidator<LoginRequest> _loginValidator;
    private readonly IValidator<RefreshTokenRequest> _refreshValidator;
    private readonly IValidator<LogoutRequest> _logoutValidator;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        CineRushDbContext db,
        IJwtTokenService jwtTokenService,
        IDateTimeProvider clock,
        IValidator<RegisterRequest> registerValidator,
        IValidator<LoginRequest> loginValidator,
        IValidator<RefreshTokenRequest> refreshValidator,
        IValidator<LogoutRequest> logoutValidator,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _db = db;
        _jwtTokenService = jwtTokenService;
        _clock = clock;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _refreshValidator = refreshValidator;
        _logoutValidator = logoutValidator;
        _logger = logger;
    }

    public async Task<AuthTokenResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        await _registerValidator.ValidateAndThrowAsync(request, cancellationToken);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var existing = await _userManager.FindByEmailAsync(normalizedEmail);
        if (existing is not null)
        {
            throw new DomainException("EMAIL_ALREADY_EXISTS", "An account with this email already exists.");
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = normalizedEmail,
            Email = normalizedEmail,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            CreatedAt = _clock.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            var errorMessage = string.Join(" ", createResult.Errors.Select(e => e.Description));
            throw new DomainException("AUTH_REGISTRATION_FAILED", errorMessage);
        }

        await _userManager.AddToRoleAsync(user, AppRoles.Customer);
        _logger.LogInformation("Registered new customer account {UserId} ({Email})", user.Id, user.Email);

        return await IssueTokenPairAsync(user, cancellationToken);
    }

    public async Task<AuthTokenResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        await _loginValidator.ValidateAndThrowAsync(request, cancellationToken);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user is null)
        {
            throw new DomainException("AUTH_INVALID_CREDENTIALS", "Invalid email or password.");
        }

        var signInResult = await _signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (signInResult.IsLockedOut)
        {
            _logger.LogWarning("Locked out account login attempt for {UserId}", user.Id);
            throw new DomainException("AUTH_ACCOUNT_LOCKED", "Account is temporarily locked due to multiple failed login attempts. Please try again later.");
        }

        if (!signInResult.Succeeded)
        {
            throw new DomainException("AUTH_INVALID_CREDENTIALS", "Invalid email or password.");
        }

        return await IssueTokenPairAsync(user, cancellationToken);
    }

    public async Task<AuthTokenResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        await _refreshValidator.ValidateAndThrowAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var incomingHash = _jwtTokenService.HashToken(request.RefreshToken);

        var storedToken = await _db.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == incomingHash, cancellationToken);

        if (storedToken is null)
        {
            throw new DomainException("AUTH_INVALID_REFRESH_TOKEN", "Refresh token is invalid.");
        }

        // Reuse detection: presenting an already-revoked token signals possible token theft.
        // Immediately revoke the user's entire active refresh token family.
        if (storedToken.IsRevoked)
        {
            _logger.LogWarning(
                "Refresh token reuse detected for user {UserId}. Revoking all active refresh tokens.",
                storedToken.UserId);

            await RevokeAllActiveTokensForUserAsync(storedToken.UserId, now, cancellationToken);
            throw new DomainException(
                "AUTH_REFRESH_TOKEN_REUSE_DETECTED",
                "Refresh token reuse detected. All active sessions have been revoked; please sign in again.");
        }

        if (storedToken.IsExpired(now))
        {
            throw new DomainException("AUTH_REFRESH_TOKEN_EXPIRED", "Refresh token has expired. Please sign in again.");
        }

        var user = await _userManager.FindByIdAsync(storedToken.UserId.ToString());
        if (user is null)
        {
            throw new DomainException("AUTH_USER_NOT_FOUND", "User account no longer exists.");
        }

        var roles = await _userManager.GetRolesAsync(user);
        var (accessToken, accessExpiresAt) = _jwtTokenService.GenerateAccessToken(user, roles);
        var (newRawRefresh, newRefreshHash, newRefreshExpiresAt) = _jwtTokenService.GenerateRefreshToken();

        storedToken.Revoke(now, replacedByTokenHash: newRefreshHash);
        _db.RefreshTokens.Add(new RefreshToken(user.Id, newRefreshHash, newRefreshExpiresAt));
        await _db.SaveChangesAsync(cancellationToken);

        return new AuthTokenResponse(
            accessToken,
            accessExpiresAt,
            newRawRefresh,
            newRefreshExpiresAt,
            new UserProfileDto(user.Id, user.Email ?? string.Empty, user.FullName, roles.ToArray()));
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default)
    {
        await _logoutValidator.ValidateAndThrowAsync(request, cancellationToken);

        var incomingHash = _jwtTokenService.HashToken(request.RefreshToken);
        var storedToken = await _db.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == incomingHash, cancellationToken);

        if (storedToken is not null && !storedToken.IsRevoked)
        {
            storedToken.Revoke(_clock.UtcNow);
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<UserProfileDto> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            throw new DomainException("USER_NOT_FOUND", "User account not found.");
        }

        var roles = await _userManager.GetRolesAsync(user);
        return new UserProfileDto(user.Id, user.Email ?? string.Empty, user.FullName, roles.ToArray());
    }

    private async Task<AuthTokenResponse> IssueTokenPairAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var (accessToken, accessExpiresAt) = _jwtTokenService.GenerateAccessToken(user, roles);
        var (rawRefreshToken, refreshTokenHash, refreshExpiresAt) = _jwtTokenService.GenerateRefreshToken();

        _db.RefreshTokens.Add(new RefreshToken(user.Id, refreshTokenHash, refreshExpiresAt));
        await _db.SaveChangesAsync(cancellationToken);

        return new AuthTokenResponse(
            accessToken,
            accessExpiresAt,
            rawRefreshToken,
            refreshExpiresAt,
            new UserProfileDto(user.Id, user.Email ?? string.Empty, user.FullName, roles.ToArray()));
    }

    private async Task RevokeAllActiveTokensForUserAsync(Guid userId, DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > utcNow)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(utcNow);
        }

        if (activeTokens.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }
}
