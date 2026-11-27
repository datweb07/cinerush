using CineRush.Application.Auth.DTOs;
using CineRush.Application.Auth.Validators;

namespace CineRush.UnitTests.Auth;

public class AuthValidatorTests
{
    [Fact]
    public void RegisterValidator_ValidRequest_Passes()
    {
        var validator = new RegisterRequestValidator();
        var request = new RegisterRequest("user@cinerush.local", "Strong@123", "Strong@123", "Nguyen Van A");

        var result = validator.Validate(request);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void RegisterValidator_WeakPasswordAndMismatch_Fails()
    {
        var validator = new RegisterRequestValidator();
        var request = new RegisterRequest("invalid-email", "weak", "different", "");

        var result = validator.Validate(request);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.Email));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.Password));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.ConfirmPassword));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.FullName));
    }

    [Fact]
    public void LoginValidator_EmptyCredentials_Fails()
    {
        var validator = new LoginRequestValidator();
        var result = validator.Validate(new LoginRequest("", ""));

        Assert.False(result.IsValid);
        Assert.Equal(2, result.Errors.Select(e => e.PropertyName).Distinct().Count());
    }

    [Fact]
    public void RefreshValidator_EmptyToken_Fails()
    {
        var validator = new RefreshTokenRequestValidator();
        var result = validator.Validate(new RefreshTokenRequest(""));

        Assert.False(result.IsValid);
    }
}
