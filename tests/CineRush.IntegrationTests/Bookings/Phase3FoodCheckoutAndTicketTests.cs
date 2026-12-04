using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Web;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Bookings;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CineRush.IntegrationTests.Bookings;

public sealed class VnPayGatewaySignatureTests
{
    [Fact]
    public async Task VnPaySandboxGateway_SignsRedirectUrl_AndVerifiesReturnSignature()
    {
        var gateway = new VnPaySandboxPaymentGateway(Options.Create(new VnPayOptions
        {
            TmnCode = "TESTTMN1",
            HashSecret = "SUPER_SECRET_VNPAY_SANDBOX_KEY_2026",
            PaymentUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html"
        }));

        Assert.True(gateway.IsConfigured);
        Assert.True(gateway.SupportsMethod("VNPay"));

        var init = await gateway.InitializePaymentAsync(new PaymentGatewayInitRequest(
            Guid.NewGuid(),
            "CR-20261204-ABCD",
            "MOCKTX-20261204-9999",
            189_000m,
            "VNPay",
            "https://cinerush.vn/api/v1/payments/vnpay/return",
            "127.0.0.1"));

        Assert.True(init.RequiresRedirect);
        Assert.NotNull(init.RedirectUrl);

        var uri = new Uri(init.RedirectUrl!);
        var parsed = HttpUtility.ParseQueryString(uri.Query);
        var queryDict = parsed.AllKeys
            .Where(k => k is not null)
            .ToDictionary(k => k!, k => parsed[k!] ?? string.Empty, StringComparer.OrdinalIgnoreCase);

        Assert.True(gateway.VerifyReturnSignature(queryDict));

        // Tampering with amount must fail signature check
        queryDict["vnp_Amount"] = "100";
        Assert.False(gateway.VerifyReturnSignature(queryDict));
    }
}

public sealed class Phase3FoodCheckoutAndTicketTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public Phase3FoodCheckoutAndTicketTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task FoodMenu_And_BookingWithFoodVoucherAndCheckoutIdempotency_WorkEndToEnd()
    {
        using var client = _factory.CreateClient();

        // 1. Verify active F&B menu endpoint
        var foodRes = await client.GetAsync("/api/v1/food");
        foodRes.EnsureSuccessStatusCode();
        var foodItems = await foodRes.Content.ReadFromJsonAsync<FoodItemDto[]>();
        Assert.NotNull(foodItems);
        Assert.True(foodItems!.Length >= 3);
        var comboSolo = foodItems.First(f => f.Name.Contains("Solo", StringComparison.OrdinalIgnoreCase));

        // 2. Register fresh customer
        var email = $"phase3-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Phase 3 Customer"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // 3. Pick available seat & hold
        var (showtimeId, seatId, seatPrice) = await PickAvailableSeatAsync();
        var holdRes = await client.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        // 4. Preview voucher on Seat + 2x Combo Solo subtotal
        var expectedSubtotal = seatPrice + (comboSolo.Price * 2);
        var previewRes = await client.PostAsJsonAsync("/api/v1/bookings/preview-voucher",
            new PreviewVoucherRequest("WELCOME20", expectedSubtotal));
        previewRes.EnsureSuccessStatusCode();
        var preview = await previewRes.Content.ReadFromJsonAsync<PreviewVoucherResponse>();
        Assert.NotNull(preview);
        Assert.True(preview!.DiscountAmount > 0);
        Assert.Equal(expectedSubtotal - preview.DiscountAmount, preview.FinalAmount);

        // 5. Create booking with FoodItems + Voucher, retried 3 times with same Idempotency-Key
        var bookingIdemKey = $"phase3-book-{Guid.NewGuid():N}";
        var bookingPayload = new CreateBookingRequest(
            showtimeId,
            [seatId],
            "WELCOME20",
            [new BookingFoodItemRequest(comboSolo.Id, 2)]);

        Guid? createdBookingId = null;
        var replayedCount = 0;

        for (var i = 0; i < 3; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
            {
                Content = JsonContent.Create(bookingPayload)
            };
            req.Headers.Add("Idempotency-Key", bookingIdemKey);

            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
            var dto = await res.Content.ReadFromJsonAsync<BookingDetailDto>();
            Assert.NotNull(dto);
            Assert.Equal(expectedSubtotal, dto!.SubtotalAmount);
            Assert.Equal(preview.DiscountAmount, dto.DiscountAmount);
            Assert.Equal(preview.FinalAmount, dto.TotalAmount);
            Assert.NotNull(dto.FoodItems);
            Assert.Single(dto.FoodItems!);
            Assert.Equal(2, dto.FoodItems!.First().Quantity);

            if (i == 0)
            {
                createdBookingId = dto.Id;
            }
            else
            {
                Assert.Equal(createdBookingId, dto.Id);
                if (res.Headers.TryGetValues("X-Idempotency-Replayed", out var vals) && vals.Contains("true"))
                {
                    replayedCount++;
                }
            }
        }
        Assert.Equal(2, replayedCount);

        // 6. Checkout via unified IPaymentGateway endpoint with MoMo + Idempotency-Key
        var payIdemKey = $"phase3-pay-{Guid.NewGuid():N}";
        using var payReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/checkout")
        {
            Content = JsonContent.Create(new CheckoutPaymentRequest(createdBookingId!.Value, "MoMo"))
        };
        payReq.Headers.Add("Idempotency-Key", payIdemKey);

        var payRes = await client.SendAsync(payReq);
        payRes.EnsureSuccessStatusCode();
        var checkout = await payRes.Content.ReadFromJsonAsync<CheckoutPaymentResponse>();
        Assert.NotNull(checkout);
        Assert.False(checkout!.RequiresRedirect);
        Assert.Equal("MoMo", checkout.PaymentMethod);
        Assert.NotNull(checkout.Booking);
        Assert.Equal(BookingStatus.Confirmed, checkout.Booking!.Status);
        Assert.Equal("MoMo", checkout.Booking.LatestPayment?.PaymentMethod);
        Assert.Single(checkout.Booking.Tickets);

        // 7. Resend ticket email endpoint succeeds for confirmed booking
        var resendRes = await client.PostAsync($"/api/v1/bookings/{createdBookingId.Value}/resend-email", null);
        Assert.Equal(HttpStatusCode.NoContent, resendRes.StatusCode);
    }

    [Fact]
    public async Task ShareSeatMap_AllowsAnonymousReadOnlyViewingWithHighlightedSeats()
    {
        var (showtimeId, _, _) = await PickAvailableSeatAsync();
        using var client = _factory.CreateClient();

        var res = await client.GetAsync($"/Bookings/ShareSeatMap?showtimeId={showtimeId}&seats=A1,A2");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var html = await res.Content.ReadAsStringAsync();
        Assert.Contains("Chế độ xem cùng bạn bè", html);
        Assert.Contains("A1, A2", html);
    }

    private async Task<(Guid ShowtimeId, Guid ShowtimeSeatId, decimal Price)> PickAvailableSeatAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
        var now = DateTimeOffset.UtcNow;

        var seat = await db.ShowtimeSeats
            .AsNoTracking()
            .Where(s => s.Status == ShowtimeSeatStatus.Available && s.Showtime.StartsAt > now.AddHours(3))
            .OrderBy(s => s.SeatId)
            .FirstAsync();

        return (seat.ShowtimeId, seat.Id, seat.Price);
    }
}
