using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CineRush.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CineRush.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>
    /// Supported values: "LogOnly" (dev/test), "Resend" (HTTP API), "Brevo" (HTTP API).
    /// </summary>
    public string Provider { get; set; } = "LogOnly";
    public string ApiKey { get; set; } = string.Empty;
    public string FromAddress { get; set; } = "onboarding@resend.dev";
    public string FromName { get; set; } = "CineRush Tickets";

    /// <summary>
    /// Optional artificial latency (ms) in LogOnly mode to simulate real external HTTP email I/O during Benchmark #3.
    /// </summary>
    public int SimulatedHttpDelayMs { get; set; } = 0;
}

public sealed class HttpEmailService : IEmailService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly EmailOptions _options;
    private readonly ILogger<HttpEmailService> _logger;

    public HttpEmailService(
        IHttpClientFactory httpClientFactory,
        IOptions<EmailOptions> options,
        ILogger<HttpEmailService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendBookingConfirmationAsync(BookingConfirmationEmail email, CancellationToken cancellationToken = default)
    {
        var subject = $"[CineRush] Vé điện tử phim {email.MovieTitle} ({email.BookingCode})";
        var html = BuildHtml(email);
        await SendTransactionalEmailAsync(email.ToEmail, email.CustomerName, subject, html, cancellationToken);
    }

    public async Task SendTransactionalEmailAsync(
        string toEmail,
        string toName,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey) ||
            string.Equals(_options.Provider, "LogOnly", StringComparison.OrdinalIgnoreCase))
        {
            if (_options.SimulatedHttpDelayMs > 0)
            {
                await Task.Delay(_options.SimulatedHttpDelayMs, cancellationToken);
            }

            _logger.LogInformation("Email [LogOnly] Subject={Subject}", subject);
            return;
        }

        if (string.Equals(_options.Provider, "Resend", StringComparison.OrdinalIgnoreCase))
        {
            await SendViaResendAsync(toEmail, subject, htmlBody, cancellationToken);
            return;
        }

        if (string.Equals(_options.Provider, "Brevo", StringComparison.OrdinalIgnoreCase))
        {
            await SendViaBrevoAsync(toEmail, toName, subject, htmlBody, cancellationToken);
            return;
        }

        throw new InvalidOperationException($"Unsupported email provider '{_options.Provider}'. Use LogOnly, Resend, or Brevo.");
    }

    private async Task SendViaResendAsync(string toEmail, string subject, string html, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("EmailHttpApi");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        var body = new
        {
            from = $"{_options.FromName} <{_options.FromAddress}>",
            to = new[] { toEmail },
            subject,
            html
        };
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        using var res = await client.SendAsync(req, cancellationToken);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Resend HTTP API failed ({(int)res.StatusCode}): {err}");
        }
    }

    private async Task SendViaBrevoAsync(string toEmail, string customerName, string subject, string html, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("EmailHttpApi");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
        req.Headers.Add("api-key", _options.ApiKey);

        var body = new
        {
            sender = new { name = _options.FromName, email = _options.FromAddress },
            to = new[] { new { email = toEmail, name = customerName } },
            subject,
            htmlContent = html
        };
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        using var res = await client.SendAsync(req, cancellationToken);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Brevo HTTP API failed ({(int)res.StatusCode}): {err}");
        }
    }

    private static string BuildHtml(BookingConfirmationEmail email) => $"""
        <div style="font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto;">
            <h2 style="color: #dc3545;">CineRush Ticket Confirmation</h2>
            <p>Hi <strong>{System.Net.WebUtility.HtmlEncode(email.CustomerName)}</strong>,</p>
            <p>Your booking <strong>{email.BookingCode}</strong> is confirmed!</p>
            <ul>
                <li><strong>Movie:</strong> {System.Net.WebUtility.HtmlEncode(email.MovieTitle)}</li>
                <li><strong>Cinema:</strong> {System.Net.WebUtility.HtmlEncode(email.CinemaName)} ({System.Net.WebUtility.HtmlEncode(email.AuditoriumName)})</li>
                <li><strong>Showtime:</strong> {email.ShowtimeStartsAt:yyyy-MM-dd HH:mm} UTC</li>
                <li><strong>Seats:</strong> {string.Join(", ", email.SeatCodes)}</li>
                <li><strong>Tickets:</strong> {string.Join(", ", email.TicketCodes)}</li>
                <li><strong>Total Paid:</strong> {email.TotalAmount:N0} VND</li>
            </ul>
            <p>Show your QR e-ticket inside <strong>My Bookings</strong> at the cinema entrance.</p>
        </div>
        """;
}
