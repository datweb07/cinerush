using Asp.Versioning;
using CineRush.Application.Account;
using CineRush.Application.Common.Interfaces;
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
public sealed class AccountPrivacyAndSupportApiController : ControllerBase
{
    private readonly IAccountPrivacyAndSupportService _service;
    private readonly ICurrentUserService _currentUser;

    public AccountPrivacyAndSupportApiController(
        IAccountPrivacyAndSupportService service,
        ICurrentUserService currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    [HttpGet("account/notification-preferences")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<ActionResult<NotificationPreferenceDto>> GetNotificationPreferences(CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _service.GetNotificationPreferencesAsync(_currentUser.UserId.Value, ct));
    }

    [HttpPut("account/notification-preferences")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    public async Task<ActionResult<NotificationPreferenceDto>> UpdateNotificationPreferences(
        [FromBody] UpdateNotificationPreferenceRequest request,
        CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _service.UpdateNotificationPreferencesAsync(_currentUser.UserId.Value, request, ct));
    }

    [HttpGet("account/unsubscribe")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<ActionResult<object>> Unsubscribe([FromQuery] string token, CancellationToken ct = default)
    {
        var ok = await _service.UnsubscribeByTokenAsync(token, ct);
        if (!ok)
            return NotFound(new { message = "Liên kết hủy đăng ký không hợp lệ hoặc đã hết hạn." });

        return Ok(new { unsubscribed = true, message = "Bạn đã hủy đăng ký nhận email khuyến mãi từ CineRush thành công." });
    }

    [HttpGet("account/personal-data/export")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<ActionResult<PersonalDataExportDto>> ExportPersonalData(CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _service.ExportPersonalDataAsync(_currentUser.UserId.Value, ct));
    }

    [HttpPost("account/anonymize")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    public async Task<ActionResult<object>> AnonymizeAccount(CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        await _service.AnonymizeAccountAsync(_currentUser.UserId.Value, ct);
        return Ok(new { anonymized = true, message = "Tài khoản của bạn đã được ẩn danh theo yêu cầu bảo vệ dữ liệu cá nhân." });
    }

    [HttpPost("support/tickets")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    public async Task<ActionResult<SupportTicketDto>> CreateSupportTicket(
        [FromBody] CreateSupportTicketRequest request,
        CancellationToken ct = default)
    {
        var created = await _service.CreateSupportTicketAsync(request, _currentUser.UserId, ct);
        return Ok(created);
    }

    [HttpGet("support/tickets/{ticketCode}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<ActionResult<SupportTicketDto>> LookupSupportTicket(
        string ticketCode,
        [FromQuery] string email,
        CancellationToken ct = default)
    {
        return Ok(await _service.LookupSupportTicketAsync(ticketCode, email, ct));
    }

    [HttpGet("support/tickets/me")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    public async Task<ActionResult<IReadOnlyCollection<SupportTicketDto>>> GetMySupportTickets(CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _service.GetMySupportTicketsAsync(_currentUser.UserId.Value, ct));
    }
}
