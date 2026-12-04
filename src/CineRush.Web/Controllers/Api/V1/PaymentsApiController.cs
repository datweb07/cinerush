using Asp.Versioning;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/payments/mock")]
[Produces("application/json")]
public sealed class PaymentsApiController : ControllerBase
{
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public PaymentsApiController(
        IBookingService bookingService,
        ICurrentUserService currentUser,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        _bookingService = bookingService;
        _currentUser = currentUser;
        _environment = environment;
        _configuration = configuration;
    }

    /// <summary>
    /// Completes a mock payment for the user's pending booking (triggers HMAC-signed payment confirmation).
    /// Protected by Idempotency-Key.
    /// </summary>
    [HttpPost("complete")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [Idempotent(Required = true)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(typeof(BookingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BookingDetailDto>> CompleteMockPayment(
        [FromBody] CompleteMockPaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var allowBenchmarkMode =
            _environment.IsDevelopment() ||
            _configuration.GetValue<bool>("Features:AllowBenchmarkHeaders") ||
            User.IsInRole(AppRoles.Admin);

        var syncMode = allowBenchmarkMode && string.Equals(
            Request.Headers["X-PostCheckout-Mode"].FirstOrDefault(),
            "sync",
            StringComparison.OrdinalIgnoreCase);

        Response.Headers["X-PostCheckout-Mode"] = syncMode ? "sync" : "async";
        var result = await _bookingService.CompleteMockPaymentAsync(
            request, _currentUser.UserId.Value, processSynchronously: syncMode, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// External-style mock payment gateway webhook secured with X-Mock-Signature (HMAC-SHA256).
    /// </summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(BookingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<BookingDetailDto>> MockWebhook(
        [FromBody] MockPaymentWebhookRequest request,
        CancellationToken cancellationToken)
    {
        var signature = Request.Headers["X-Mock-Signature"].FirstOrDefault() ?? string.Empty;
        var result = await _bookingService.HandleMockPaymentWebhookAsync(request, signature, processSynchronously: false, cancellationToken);
        return Ok(result);
    }
}
