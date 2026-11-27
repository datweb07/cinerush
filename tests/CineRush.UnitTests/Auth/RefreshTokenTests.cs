using CineRush.Domain.Common;
using CineRush.Domain.Entities;

namespace CineRush.UnitTests.Auth;

public class RefreshTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NewRefreshToken_BeforeExpiry_IsActive()
    {
        var token = new RefreshToken(Guid.NewGuid(), "sha256-hash-1", Now.AddDays(7));

        Assert.True(token.IsActive(Now.AddDays(1)));
        Assert.False(token.IsRevoked);
        Assert.False(token.IsExpired(Now.AddDays(1)));
    }

    [Fact]
    public void RefreshToken_AtOrAfterExpiry_IsNotActive()
    {
        var token = new RefreshToken(Guid.NewGuid(), "sha256-hash-2", Now.AddDays(7));

        Assert.True(token.IsExpired(Now.AddDays(7)));
        Assert.False(token.IsActive(Now.AddDays(7)));
    }

    [Fact]
    public void Revoke_SetsRevokedAtAndReplacementHash()
    {
        var token = new RefreshToken(Guid.NewGuid(), "sha256-old", Now.AddDays(7));

        token.Revoke(Now.AddHours(2), replacedByTokenHash: "sha256-new");

        Assert.True(token.IsRevoked);
        Assert.False(token.IsActive(Now.AddHours(2)));
        Assert.Equal(Now.AddHours(2), token.RevokedAt);
        Assert.Equal("sha256-new", token.ReplacedByTokenHash);
    }

    [Fact]
    public void Constructor_EmptyHash_ThrowsDomainException()
    {
        var ex = Assert.Throws<DomainException>(() => new RefreshToken(Guid.NewGuid(), "  ", Now.AddDays(7)));
        Assert.Equal("REFRESH_TOKEN_HASH_REQUIRED", ex.ErrorCode);
    }
}
