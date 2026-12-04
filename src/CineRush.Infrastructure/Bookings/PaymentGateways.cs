using System.Net;
using System.Security.Cryptography;
using System.Text;
using CineRush.Application.Bookings.Interfaces;
using Microsoft.Extensions.Options;

namespace CineRush.Infrastructure.Bookings;

public sealed class VnPayOptions
{
    public const string SectionName = "Payment:VnPay";

    public string TmnCode { get; set; } = string.Empty;
    public string HashSecret { get; set; } = string.Empty;
    public string PaymentUrl { get; set; } = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
}

/// <summary>
/// Default local/zero-cost payment gateway fallback. Completes payments via the existing HMAC-signed
/// internal booking confirmation pipeline without external API keys.
/// </summary>
public sealed class MockPaymentGateway : IPaymentGateway
{
    public string Name => "CineRushPay";
    public bool IsConfigured => true;

    public bool SupportsMethod(string paymentMethod) => true;

    public Task<PaymentGatewayInitResult> InitializePaymentAsync(
        PaymentGatewayInitRequest request,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PaymentGatewayInitResult(
            Name,
            string.IsNullOrWhiteSpace(request.PaymentMethod) ? "VietQR" : request.PaymentMethod.Trim(),
            RequiresRedirect: false,
            RedirectUrl: null));
    }

    public bool VerifyReturnSignature(IReadOnlyDictionary<string, string> queryParams) => true;
}

/// <summary>
/// Optional VNPay Sandbox adapter behind IPaymentGateway. Active when Payment:VnPay:TmnCode and
/// Payment:VnPay:HashSecret are configured via environment variables.
/// </summary>
public sealed class VnPaySandboxPaymentGateway : IPaymentGateway
{
    private readonly VnPayOptions _options;

    public VnPaySandboxPaymentGateway(IOptions<VnPayOptions> options)
    {
        _options = options.Value;
    }

    public string Name => "VNPay";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.TmnCode) &&
        !string.IsNullOrWhiteSpace(_options.HashSecret);

    public bool SupportsMethod(string paymentMethod) =>
        string.Equals(paymentMethod, "VNPay", StringComparison.OrdinalIgnoreCase);

    public Task<PaymentGatewayInitResult> InitializePaymentAsync(
        PaymentGatewayInitRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("VNPay Sandbox is not configured.");

        var nowVn = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7));
        var vnpParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Version"] = "2.1.0",
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_Amount"] = ((long)(request.Amount * 100m)).ToString(),
            ["vnp_CurrCode"] = "VND",
            ["vnp_TxnRef"] = request.ProviderTxId,
            ["vnp_OrderInfo"] = $"Thanh toan ve CineRush {request.BookingCode}",
            ["vnp_OrderType"] = "other",
            ["vnp_Locale"] = "vn",
            ["vnp_ReturnUrl"] = request.ReturnUrl,
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(request.ClientIp) ? "127.0.0.1" : request.ClientIp,
            ["vnp_CreateDate"] = nowVn.ToString("yyyyMMddHHmmss"),
            ["vnp_ExpireDate"] = nowVn.AddMinutes(8).ToString("yyyyMMddHHmmss")
        };

        var queryString = BuildSignedQuery(vnpParams, _options.HashSecret);
        var redirectUrl = $"{_options.PaymentUrl}?{queryString}";

        return Task.FromResult(new PaymentGatewayInitResult(
            Name,
            "VNPay",
            RequiresRedirect: true,
            RedirectUrl: redirectUrl));
    }

    public bool VerifyReturnSignature(IReadOnlyDictionary<string, string> queryParams)
    {
        if (!IsConfigured)
            return false;

        if (!queryParams.TryGetValue("vnp_SecureHash", out var providedHash) ||
            string.IsNullOrWhiteSpace(providedHash))
        {
            return false;
        }

        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in queryParams)
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;
            if (key.Equals("vnp_SecureHash", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("vnp_SecureHashType", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            sorted[key] = value;
        }

        var hashData = string.Join("&", sorted.Select(kv => $"{WebUtility.UrlEncode(kv.Key)}={WebUtility.UrlEncode(kv.Value)}"));
        var expectedHash = ComputeHmacSha512(_options.HashSecret, hashData);

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedHash.ToLowerInvariant()),
            Encoding.UTF8.GetBytes(providedHash.Trim().ToLowerInvariant()));
    }

    private static string BuildSignedQuery(SortedDictionary<string, string> sortedParams, string secret)
    {
        var query = string.Join("&", sortedParams.Select(kv => $"{WebUtility.UrlEncode(kv.Key)}={WebUtility.UrlEncode(kv.Value)}"));
        var secureHash = ComputeHmacSha512(secret, query);
        return $"{query}&vnp_SecureHash={secureHash}";
    }

    private static string ComputeHmacSha512(string key, string data)
    {
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(data))).ToLowerInvariant();
    }
}
