using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CineRush.Application.Bookings.Interfaces;
using Microsoft.Extensions.Options;

namespace CineRush.Infrastructure.Bookings;

public sealed class HmacPaymentSignatureService : IPaymentSignatureService
{
    private readonly BookingOptions _options;

    public HmacPaymentSignatureService(IOptions<BookingOptions> options)
    {
        _options = options.Value;
    }

    public string ComputeSignature(string providerTxId, string status, decimal amount, DateTimeOffset timestamp)
    {
        var payload = $"{providerTxId}|{status.Trim().ToUpperInvariant()}|{amount.ToString("0.00", CultureInfo.InvariantCulture)}|{timestamp.ToUnixTimeSeconds()}";
        var keyBytes = Encoding.UTF8.GetBytes(_options.MockWebhookSecret);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var hash = HMACSHA256.HashData(keyBytes, payloadBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public bool VerifySignature(string providerTxId, string status, decimal amount, DateTimeOffset timestamp, string providedSignature)
    {
        if (string.IsNullOrWhiteSpace(providedSignature))
            return false;

        var expected = ComputeSignature(providerTxId, status, amount, timestamp);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(providedSignature.Trim().ToLowerInvariant());

        return expectedBytes.Length == providedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }
}
