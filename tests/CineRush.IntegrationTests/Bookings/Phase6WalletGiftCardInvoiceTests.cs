using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Wallet;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Bookings;

public sealed class Phase6WalletGiftCardInvoiceTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public Phase6WalletGiftCardInvoiceTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task WalletConcurrentDebits_NeverDoubleSpendBalance()
    {
        // Register a fresh customer
        using var client = _factory.CreateClient();
        var email = $"wallet-race-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Wallet Racer"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        var userId = auth!.User.Id;

        // Credit exactly 100,000 VND
        using (var scope = _factory.Services.CreateScope())
        {
            var walletSvc = scope.ServiceProvider.GetRequiredService<IWalletService>();
            var topup = await walletSvc.CreditAsync(userId, 100_000m, "TopUp", "Seed balance", $"topup-{userId:N}");
            Assert.Equal(100_000m, topup.Balance);
        }

        // Fire 10 concurrent debits of 60,000 VND each -> ONLY ONE can succeed (balance ends at 40,000, never negative)
        var tasks = Enumerable.Range(0, 10).Select(async idx =>
        {
            using var scope = _factory.Services.CreateScope();
            var walletSvc = scope.ServiceProvider.GetRequiredService<IWalletService>();
            try
            {
                await walletSvc.DebitAsync(userId, 60_000m, "BookingPayment", $"Concurrent spend #{idx}", $"race-{userId:N}-{idx}");
                return true;
            }
            catch
            {
                return false;
            }
        });

        var results = await Task.WhenAll(tasks);
        Assert.Equal(1, results.Count(ok => ok));

        using (var scope = _factory.Services.CreateScope())
        {
            var walletSvc = scope.ServiceProvider.GetRequiredService<IWalletService>();
            var finalWallet = await walletSvc.GetMyWalletAsync(userId);
            Assert.Equal(40_000m, finalWallet.Balance);
        }
    }

    [Fact]
    public async Task GiftCardRedeem_WalletCheckout_SuggestVouchers_And_VatInvoicePdf_WorkEndToEnd()
    {
        using var client = _factory.CreateClient();
        var email = $"phase6-e2e-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Phase 6 User"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // 1. Purchase Gift Card (500,000 VND) and redeem into CineRush Wallet
        using var buyGcReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/gift-cards")
        {
            Content = JsonContent.Create(new PurchaseGiftCardRequest(500_000m, email, "Self", "Enjoy!"))
        };
        buyGcReq.Headers.Add("Idempotency-Key", $"gc-buy-{Guid.NewGuid():N}");
        var buyGcRes = await client.SendAsync(buyGcReq);
        Assert.Equal(HttpStatusCode.OK, buyGcRes.StatusCode);
        var card = await buyGcRes.Content.ReadFromJsonAsync<GiftCardDto>();
        Assert.NotNull(card);

        using var redeemReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/gift-cards/redeem")
        {
            Content = JsonContent.Create(new RedeemGiftCardRequest(card!.Code))
        };
        redeemReq.Headers.Add("Idempotency-Key", $"gc-redeem-{Guid.NewGuid():N}");
        var redeemRes = await client.SendAsync(redeemReq);
        Assert.Equal(HttpStatusCode.OK, redeemRes.StatusCode);
        var walletAfter = await redeemRes.Content.ReadFromJsonAsync<WalletSummaryDto>();
        Assert.Equal(500_000m, walletAfter!.Balance);

        // 2. Pick available seat & suggest best vouchers
        Guid showtimeId;
        Guid seatId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var showtime = await db.Showtimes
                .AsNoTracking()
                .Where(s => s.Status == ShowtimeStatus.Scheduled && s.StartsAt > DateTimeOffset.UtcNow.AddHours(3))
                .OrderByDescending(s => s.StartsAt)
                .FirstAsync();
            showtimeId = showtime.Id;
            seatId = await db.ShowtimeSeats
                .AsNoTracking()
                .Where(ss => ss.ShowtimeId == showtimeId && ss.Status == ShowtimeSeatStatus.Available)
                .Select(ss => ss.Id)
                .FirstAsync();
        }

        var suggestRes = await client.PostAsJsonAsync("/api/v1/bookings/suggest-vouchers",
            new SuggestVouchersRequest(showtimeId, 200_000m));
        Assert.Equal(HttpStatusCode.OK, suggestRes.StatusCode);
        var suggested = await suggestRes.Content.ReadFromJsonAsync<SuggestVouchersResponse>();
        Assert.NotNull(suggested);

        // 3. Hold -> Create Booking -> Pay with CineRushWallet
        var holdRes = await client.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        using var bookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
        {
            Content = JsonContent.Create(new CreateBookingRequest(showtimeId, [seatId], null))
        };
        bookReq.Headers.Add("Idempotency-Key", $"p6-book-{Guid.NewGuid():N}");
        var bookRes = await client.SendAsync(bookReq);
        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var booking = await bookRes.Content.ReadFromJsonAsync<BookingDetailDto>();

        using var payReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/checkout")
        {
            Content = JsonContent.Create(new CheckoutPaymentRequest(booking!.Id, "CineRushWallet"))
        };
        payReq.Headers.Add("Idempotency-Key", $"p6-pay-{Guid.NewGuid():N}");
        var payRes = await client.SendAsync(payReq);
        Assert.Equal(HttpStatusCode.OK, payRes.StatusCode);

        // 4. Check Payment Status endpoint
        var statusRes = await client.GetAsync($"/api/v1/payments/status/{booking.Id}");
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);
        var statusDto = await statusRes.Content.ReadFromJsonAsync<PaymentStatusDto>();
        Assert.Equal("Succeeded", statusDto!.PaymentStatus);

        // 5. Request VAT Invoice & download valid %PDF-1.4 receipt
        var invRes = await client.PostAsJsonAsync("/api/v1/invoices",
            new CreateInvoiceRequestDto(booking.Id, "0312345678", "Cong Ty TNHH CineRush Demo", "123 Nguyen Hue, Q1, HCMC", email));
        Assert.Equal(HttpStatusCode.OK, invRes.StatusCode);
        var invDto = await invRes.Content.ReadFromJsonAsync<InvoiceDto>();
        Assert.StartsWith("INV-", invDto!.InvoiceNumber);

        var pdfRes = await client.GetAsync($"/api/v1/invoices/booking/{booking.Id}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdfRes.StatusCode);
        Assert.Equal("application/pdf", pdfRes.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfRes.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 200);
        Assert.Equal("%PDF-1.4", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 8));
    }
}
