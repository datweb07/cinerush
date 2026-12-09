using Asp.Versioning;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Wallet;
using CineRush.Domain.Constants;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}")]
[Produces("application/json")]
public sealed class WalletAndInvoicesApiController : ControllerBase
{
    private readonly IWalletService _walletService;
    private readonly IGiftCardService _giftCardService;
    private readonly IInvoiceService _invoiceService;
    private readonly ICurrentUserService _currentUser;

    public WalletAndInvoicesApiController(
        IWalletService walletService,
        IGiftCardService giftCardService,
        IInvoiceService invoiceService,
        ICurrentUserService currentUser)
    {
        _walletService = walletService;
        _giftCardService = giftCardService;
        _invoiceService = invoiceService;
        _currentUser = currentUser;
    }

    [HttpGet("wallet/me")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<ActionResult<WalletSummaryDto>> GetMyWallet(CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _walletService.GetMyWalletAsync(_currentUser.UserId.Value, cancellationToken));
    }

    [HttpPost("wallet/topup")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [Idempotent(Required = true)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    public async Task<ActionResult<WalletSummaryDto>> TopUpWallet(
        [FromBody] WalletTopUpRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        var idemKey = Request.Headers["Idempotency-Key"].FirstOrDefault() ?? $"topup-{Guid.NewGuid():N}";
        var desc = string.IsNullOrWhiteSpace(request.Description) ? "Nạp tiền vào Ví CineRush" : request.Description.Trim();
        var summary = await _walletService.CreditAsync(
            _currentUser.UserId.Value,
            request.Amount,
            "TopUp",
            desc,
            idemKey,
            null,
            cancellationToken);
        return Ok(summary);
    }

    [HttpPost("gift-cards")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [Idempotent(Required = true)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    public async Task<ActionResult<GiftCardDto>> PurchaseGiftCard(
        [FromBody] PurchaseGiftCardRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        var card = await _giftCardService.PurchaseAsync(_currentUser.UserId.Value, request, cancellationToken);
        return Ok(card);
    }

    [HttpGet("gift-cards/{code}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<ActionResult<GiftCardDto>> GetGiftCard(string code, CancellationToken cancellationToken)
    {
        return Ok(await _giftCardService.GetByCodeAsync(code, cancellationToken));
    }

    [HttpPost("gift-cards/redeem")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [Idempotent(Required = true)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    public async Task<ActionResult<WalletSummaryDto>> RedeemGiftCard(
        [FromBody] RedeemGiftCardRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        var summary = await _giftCardService.RedeemToWalletAsync(_currentUser.UserId.Value, request.Code, cancellationToken);
        return Ok(summary);
    }

    [HttpPost("invoices")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    public async Task<ActionResult<InvoiceDto>> RequestVatInvoice(
        [FromBody] CreateInvoiceRequestDto request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        var invoice = await _invoiceService.RequestVatInvoiceAsync(_currentUser.UserId.Value, request, cancellationToken);
        return Ok(invoice);
    }

    [HttpGet("invoices/booking/{bookingId:guid}/pdf")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<IActionResult> DownloadReceiptPdf(Guid bookingId, CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        var isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
        var (pdfBytes, fileName) = await _invoiceService.GenerateReceiptPdfAsync(bookingId, _currentUser.UserId.Value, isStaffOrAdmin, cancellationToken);
        return File(pdfBytes, "application/pdf", fileName);
    }
}
