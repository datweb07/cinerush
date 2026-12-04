using System.Security.Claims;
using System.Text;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using CineRush.Infrastructure.Identity;
using CineRush.Infrastructure.Persistence;
using CineRush.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Web.Controllers;

public sealed class AccountController : Controller
{
    private static readonly HashSet<string> AllowedAvatarExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp"
    };
    private const long MaxAvatarBytes = 2 * 1024 * 1024; // 2 MB

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly CineRushDbContext _db;
    private readonly IImageStorageService _imageStorage;
    private readonly IEmailService _emailService;
    private readonly IDateTimeProvider _clock;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        CineRushDbContext db,
        IImageStorageService imageStorage,
        IEmailService emailService,
        IDateTimeProvider clock,
        IConfiguration configuration,
        ILogger<AccountController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _db = db;
        _imageStorage = imageStorage;
        _emailService = emailService;
        _clock = clock;
        _configuration = configuration;
        _logger = logger;
    }

    private bool IsGoogleOAuthEnabled =>
        !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientId"]) &&
        !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientSecret"]);

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        ViewBag.GoogleOAuthEnabled = IsGoogleOAuthEnabled;
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        ViewBag.GoogleOAuthEnabled = IsGoogleOAuthEnabled;
        if (!ModelState.IsValid)
            return View(model);

        var normalizedEmail = model.Email.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không chính xác.");
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            user,
            model.Password,
            isPersistent: model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            _logger.LogInformation("User {UserId} signed in via MVC cookie.", user.Id);
            if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                return LocalRedirect(model.ReturnUrl);

            return RedirectToAction("Index", "Home");
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Tài khoản tạm thời bị khóa do nhập sai nhiều lần. Vui lòng thử lại sau ít phút.");
            return View(model);
        }

        ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không chính xác.");
        return View(model);
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        ViewBag.GoogleOAuthEnabled = IsGoogleOAuthEnabled;
        return View(new RegisterViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken cancellationToken = default)
    {
        ViewBag.GoogleOAuthEnabled = IsGoogleOAuthEnabled;
        if (!ModelState.IsValid)
            return View(model);

        var normalizedEmail = model.Email.Trim().ToLowerInvariant();
        var existing = await _userManager.FindByEmailAsync(normalizedEmail);
        if (existing is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "Email này đã được đăng ký tài khoản.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = normalizedEmail,
            Email = normalizedEmail,
            EmailConfirmed = false,
            FullName = model.FullName.Trim(),
            CreatedAt = _clock.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            foreach (var error in createResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        await _userManager.AddToRoleAsync(user, AppRoles.Customer);
        await SendVerificationEmailSafeAsync(user, cancellationToken);
        await _signInManager.SignInAsync(user, isPersistent: false);

        TempData["SuccessMessage"] = "Đăng ký thành công! Vui lòng kiểm tra hộp thư để xác minh email của bạn.";

        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return LocalRedirect(model.ReturnUrl);

        return RedirectToAction(nameof(Profile));
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail(Guid userId, string token)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || string.IsNullOrWhiteSpace(token))
        {
            TempData["ErrorMessage"] = "Liên kết xác minh email không hợp lệ hoặc đã hết hạn.";
            return RedirectToAction(nameof(Login));
        }

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch
        {
            TempData["ErrorMessage"] = "Mã xác minh không hợp lệ.";
            return RedirectToAction(nameof(Login));
        }

        var result = await _userManager.ConfirmEmailAsync(user, decodedToken);
        if (result.Succeeded)
        {
            TempData["SuccessMessage"] = "Email của bạn đã được xác minh thành công!";
        }
        else
        {
            TempData["ErrorMessage"] = "Không thể xác minh email. Liên kết có thể đã hết hạn, vui lòng yêu cầu gửi lại.";
        }

        return User.Identity?.IsAuthenticated == true
            ? RedirectToAction(nameof(Profile))
            : RedirectToAction(nameof(Login));
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendVerificationEmail(CancellationToken cancellationToken = default)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return RedirectToAction(nameof(Login));

        if (user.EmailConfirmed)
        {
            TempData["SuccessMessage"] = "Email của bạn đã được xác minh trước đó.";
            return RedirectToAction(nameof(Profile));
        }

        await SendVerificationEmailSafeAsync(user, cancellationToken);
        TempData["SuccessMessage"] = "Đã gửi lại email xác minh. Vui lòng kiểm tra hộp thư (hoặc thư mục Spam).";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
            return View(model);

        var normalizedEmail = model.Email.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user is not null && !string.IsNullOrWhiteSpace(user.Email))
        {
            var rawToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
            var resetUrl = Url.Action(nameof(ResetPassword), "Account", new { email = user.Email, token = encodedToken }, Request.Scheme);

            var html = $"""
                <div style="font-family: Arial, sans-serif; max-width: 560px; margin: 0 auto;">
                    <h2 style="color: #e50914;">Đặt lại mật khẩu CineRush</h2>
                    <p>Xin chào <strong>{System.Net.WebUtility.HtmlEncode(user.FullName)}</strong>,</p>
                    <p>Chúng tôi nhận được yêu cầu đặt lại mật khẩu cho tài khoản của bạn. Nhấn vào nút bên dưới để tạo mật khẩu mới:</p>
                    <p style="margin: 24px 0;">
                        <a href="{resetUrl}" style="background:#e50914;color:#fff;padding:12px 24px;text-decoration:none;border-radius:6px;font-weight:bold;">
                            Đặt lại mật khẩu
                        </a>
                    </p>
                    <p style="color:#666;font-size:13px;">Nếu bạn không thực hiện yêu cầu này, hãy bỏ qua email này.</p>
                </div>
                """;

            try
            {
                await _emailService.SendTransactionalEmailAsync(user.Email, user.FullName, "[CineRush] Yêu cầu đặt lại mật khẩu", html, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send password reset email for UserId={UserId}", user.Id);
            }
        }

        // Always show generic confirmation to prevent account enumeration
        TempData["SuccessMessage"] = "Nếu địa chỉ email tồn tại trong hệ thống, chúng tôi đã gửi hướng dẫn đặt lại mật khẩu.";
        return RedirectToAction(nameof(ForgotPassword));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ResetPassword(string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            TempData["ErrorMessage"] = "Liên kết đặt lại mật khẩu không hợp lệ.";
            return RedirectToAction(nameof(Login));
        }

        return View(new ResetPasswordViewModel { Email = email, Token = token });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email.Trim().ToLowerInvariant());
        if (user is null)
        {
            TempData["SuccessMessage"] = "Mật khẩu của bạn đã được cập nhật. Vui lòng đăng nhập lại.";
            return RedirectToAction(nameof(Login));
        }

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(model.Token));
        }
        catch
        {
            ModelState.AddModelError(string.Empty, "Mã đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.");
            return View(model);
        }

        var result = await _userManager.ResetPasswordAsync(user, decodedToken, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var err in result.Errors)
            {
                ModelState.AddModelError(string.Empty, err.Description);
            }
            return View(model);
        }

        TempData["SuccessMessage"] = "Đặt lại mật khẩu thành công! Bạn có thể đăng nhập bằng mật khẩu mới.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Profile()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return RedirectToAction(nameof(Login));

        return View(new ProfileViewModel
        {
            Email = user.Email ?? string.Empty,
            EmailConfirmed = user.EmailConfirmed,
            AvatarUrl = user.AvatarUrl,
            FullName = user.FullName,
            PhoneNumber = user.PhoneNumber,
            DateOfBirth = user.DateOfBirth
        });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(ProfileViewModel model, IFormFile? avatarFile, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return RedirectToAction(nameof(Login));

        model.Email = user.Email ?? string.Empty;
        model.EmailConfirmed = user.EmailConfirmed;
        model.AvatarUrl = user.AvatarUrl;

        if (!ModelState.IsValid)
            return View(model);

        if (avatarFile is { Length: > 0 })
        {
            if (avatarFile.Length > MaxAvatarBytes)
            {
                ModelState.AddModelError(string.Empty, "Ảnh đại diện không được vượt quá 2 MB.");
                return View(model);
            }

            var ext = Path.GetExtension(avatarFile.FileName);
            if (string.IsNullOrWhiteSpace(ext) || !AllowedAvatarExtensions.Contains(ext))
            {
                ModelState.AddModelError(string.Empty, "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WebP.");
                return View(model);
            }

            await using var stream = avatarFile.OpenReadStream();
            var uploaded = await _imageStorage.UploadImageAsync(stream, avatarFile.FileName, "avatars", cancellationToken);
            user.AvatarUrl = uploaded.Url;
            user.AvatarPublicId = uploaded.PublicId;
        }

        user.FullName = model.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim();
        user.DateOfBirth = model.DateOfBirth;

        var updateRes = await _userManager.UpdateAsync(user);
        if (!updateRes.Succeeded)
        {
            foreach (var err in updateRes.Errors)
            {
                ModelState.AddModelError(string.Empty, err.Description);
            }
            return View(model);
        }

        await _signInManager.RefreshSignInAsync(user);
        TempData["SuccessMessage"] = "Đã cập nhật hồ sơ cá nhân thành công.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return RedirectToAction(nameof(Login));

        var result = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var err in result.Errors)
            {
                ModelState.AddModelError(string.Empty, err.Description);
            }
            return View(model);
        }

        await _signInManager.RefreshSignInAsync(user);
        TempData["SuccessMessage"] = "Đổi mật khẩu thành công.";
        return RedirectToAction(nameof(ChangePassword));
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Sessions(CancellationToken cancellationToken = default)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return RedirectToAction(nameof(Login));

        var now = _clock.UtcNow;
        var tokens = await _db.RefreshTokens
            .AsNoTracking()
            .Where(t => t.UserId == user.Id)
            .OrderByDescending(t => t.CreatedAt)
            .Take(20)
            .Select(t => new UserSessionViewModel(
                t.Id,
                t.DeviceInfo ?? "Trình duyệt / Thiết bị",
                t.IpAddress ?? "Không rõ",
                t.CreatedAt,
                t.ExpiresAt,
                t.RevokedAt == null && t.ExpiresAt > now))
            .ToListAsync(cancellationToken);

        return View(tokens);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeSession(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return RedirectToAction(nameof(Login));

        var token = await _db.RefreshTokens
            .FirstOrDefaultAsync(t => t.Id == sessionId && t.UserId == user.Id, cancellationToken);

        if (token is not null && !token.IsRevoked)
        {
            token.Revoke(_clock.UtcNow);
            await _db.SaveChangesAsync(cancellationToken);
            TempData["SuccessMessage"] = "Đã thu hồi phiên đăng nhập đã chọn.";
        }

        return RedirectToAction(nameof(Sessions));
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeAllSessions(CancellationToken cancellationToken = default)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
            return RedirectToAction(nameof(Login));

        var now = _clock.UtcNow;
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null && t.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(now);
        }

        if (activeTokens.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        await _signInManager.RefreshSignInAsync(user);
        TempData["SuccessMessage"] = "Đã đăng xuất khỏi tất cả thiết bị khác thành công.";
        return RedirectToAction(nameof(Sessions));
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult ExternalLogin(string provider, string? returnUrl = null)
    {
        if (!string.Equals(provider, "Google", StringComparison.OrdinalIgnoreCase) || !IsGoogleOAuthEnabled)
            return RedirectToAction(nameof(Login));

        var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Account", new { returnUrl });
        var properties = _signInManager.ConfigureExternalAuthenticationProperties("Google", redirectUrl);
        return Challenge(properties, "Google");
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null)
    {
        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info is null)
        {
            TempData["ErrorMessage"] = "Không thể đăng nhập bằng Google. Vui lòng thử lại.";
            return RedirectToAction(nameof(Login));
        }

        var signInResult = await _signInManager.ExternalLoginSignInAsync(
            info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);

        if (signInResult.Succeeded)
        {
            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction("Index", "Home");
        }

        var email = info.Principal.FindFirstValue(ClaimTypes.Email)?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["ErrorMessage"] = "Tài khoản Google không cung cấp địa chỉ email.";
            return RedirectToAction(nameof(Login));
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = info.Principal.FindFirstValue(ClaimTypes.Name) ?? email.Split('@')[0],
                AvatarUrl = info.Principal.FindFirstValue("picture"),
                CreatedAt = _clock.UtcNow
            };

            var createRes = await _userManager.CreateAsync(user);
            if (!createRes.Succeeded)
            {
                TempData["ErrorMessage"] = "Không thể khởi tạo tài khoản từ Google.";
                return RedirectToAction(nameof(Login));
            }
            await _userManager.AddToRoleAsync(user, AppRoles.Customer);
        }

        await _userManager.AddLoginAsync(user, info);
        await _signInManager.SignInAsync(user, isPersistent: false);

        return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private async Task SendVerificationEmailSafeAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
            return;

        try
        {
            var rawToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
            var verifyUrl = Url.Action(nameof(VerifyEmail), "Account", new { userId = user.Id, token = encodedToken }, Request.Scheme);

            var html = $"""
                <div style="font-family: Arial, sans-serif; max-width: 560px; margin: 0 auto;">
                    <h2 style="color: #e50914;">Xác minh email tài khoản CineRush</h2>
                    <p>Xin chào <strong>{System.Net.WebUtility.HtmlEncode(user.FullName)}</strong>,</p>
                    <p>Cảm ơn bạn đã đăng ký thành viên CineRush. Vui lòng nhấn nút bên dưới để xác minh email của bạn:</p>
                    <p style="margin: 24px 0;">
                        <a href="{verifyUrl}" style="background:#e50914;color:#fff;padding:12px 24px;text-decoration:none;border-radius:6px;font-weight:bold;">
                            Xác minh email
                        </a>
                    </p>
                </div>
                """;

            await _emailService.SendTransactionalEmailAsync(user.Email, user.FullName, "[CineRush] Xác minh địa chỉ email", html, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send verification email for UserId={UserId}", user.Id);
        }
    }
}
