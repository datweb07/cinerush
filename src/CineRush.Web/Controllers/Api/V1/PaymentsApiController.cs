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
[Route("api/v{version:apiVersion}/payments")]
[Produces("application/json")]
public sealed class PaymentsApiController : ControllerBase
{
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly IReadOnlyCollection<IPaymentGateway> _paymentGateways;
    private readonly IPaymentSignatureService _signatureService;
    private readonly IDateTimeProvider _clock;

    public PaymentsApiController(
        IBookingService bookingService,
        ICurrentUserService currentUser,
        IHostEnvironment environment,
        IConfiguration configuration,
        IEnumerable<IPaymentGateway> paymentGateways,
        IPaymentSignatureService signatureService,
        IDateTimeProvider clock)
    {
        _bookingService = bookingService;
        _currentUser = currentUser;
        _environment = environment;
        _configuration = configuration;
        _paymentGateways = paymentGateways.ToArray();
        _signatureService = signatureService;
        _clock = clock;
    }

    /// <summary>
    /// Unified checkout endpoint backed by IPaymentGateway (uses VNPay Sandbox if selected &amp; configured,
    /// otherwise falls back cleanly to the internal gateway + async RabbitMQ ticket pipeline).
    /// Protected by Idempotency-Key.
    /// </summary>
    [HttpPost("checkout")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [Idempotent(Required = true)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(typeof(CheckoutPaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CheckoutPaymentResponse>> Checkout(
        [FromBody] CheckoutPaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var booking = await _bookingService.GetBookingByIdAsync(
            request.BookingId, _currentUser.UserId.Value, isStaffOrAdmin: false, cancellationToken);

        var method = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "VietQR" : request.PaymentMethod.Trim();

        // Pick configured external gateway (e.g. VNPay Sandbox) if requested and configured; otherwise fallback to default
        var gateway = _paymentGateways.FirstOrDefault(g =>
                g.IsConfigured && g.SupportsMethod(method) && g.Name != "CineRushPay")
            ?? _paymentGateways.First(g => g.Name == "CineRushPay");

        var returnUrl = $"{Request.Scheme}://{Request.Host}/api/v1/payments/vnpay/return";
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var initResult = await gateway.InitializePaymentAsync(
            new PaymentGatewayInitRequest(
                booking.Id,
                booking.BookingCode,
                booking.LatestPayment?.ProviderTxId ?? booking.BookingCode,
                booking.TotalAmount,
                method,
                returnUrl,
                clientIp),
            cancellationToken);

        if (initResult.RequiresRedirect && !string.IsNullOrWhiteSpace(initResult.RedirectUrl))
        {
            return Ok(new CheckoutPaymentResponse(
                booking.Id,
                booking.BookingCode,
                initResult.PaymentMethod,
                RequiresRedirect: true,
                initResult.RedirectUrl,
                Booking: null));
        }

        var confirmed = await _bookingService.CompleteMockPaymentAsync(
            new CompleteMockPaymentRequest(request.BookingId, Succeed: true, PaymentMethod: method),
            _currentUser.UserId.Value,
            processSynchronously: false,
            cancellationToken);

        return Ok(new CheckoutPaymentResponse(
            confirmed.Id,
            confirmed.BookingCode,
            method,
            RequiresRedirect: false,
            RedirectUrl: null,
            Booking: confirmed));
    }

    /// <summary>
    /// VNPay Sandbox return callback handler. Verifies HMAC-SHA512 signature before confirming booking.
    /// </summary>
    [HttpGet("vnpay/return")]
    [AllowAnonymous]
    public async Task<IActionResult> VnPayReturn(CancellationToken cancellationToken)
    {
        var vnpGateway = _paymentGateways.FirstOrDefault(g => g.Name == "VNPay" && g.IsConfigured);
        if (vnpGateway is null)
            return NotFound();

        var queryDict = Request.Query.ToDictionary(kv => kv.Key, kv => kv.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        if (!vnpGateway.VerifyReturnSignature(queryDict))
            return BadRequest(new ProblemDetails { Title = "Invalid VNPay Signature", Detail = "Chữ ký giao dịch VNPay không hợp lệ." });

        var txRef = queryDict.GetValueOrDefault("vnp_TxnRef", string.Empty);
        var responseCode = queryDict.GetValueOrDefault("vnp_ResponseCode", string.Empty);
        var amountRaw = long.TryParse(queryDict.GetValueOrDefault("vnp_Amount", "0"), out var parsed) ? parsed : 0L;
        var amount = amountRaw / 100m;

        var status = responseCode == "00" ? "SUCCEEDED" : "FAILED";
        var now = _clock.UtcNow;
        var sig = _signatureService.ComputeSignature(txRef, status, amount, now);

        var result = await _bookingService.HandleMockPaymentWebhookAsync(
            new MockPaymentWebhookRequest(txRef, status, amount, now),
            sig,
            processSynchronously: false,
            cancellationToken);

        return Redirect($"/Bookings/Confirmation/{result.Id}");
    }

    /// <summary>
    /// Completes a mock payment for the user's pending booking (triggers HMAC-signed payment confirmation).
    /// Protected by Idempotency-Key. Preserved for backward compatibility with existing tests &amp; k6 benchmarks.
    /// </summary>
    [HttpPost("mock/complete")]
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
    [HttpPost("mock/webhook")]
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
