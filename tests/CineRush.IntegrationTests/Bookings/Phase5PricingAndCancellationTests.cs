using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Bookings;

public sealed class Phase5PricingAndCancellationTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public Phase5PricingAndCancellationTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task TicketCategories_CancellationPolicies_ExtendHoldOnce_And_TieredCancel_WorkEndToEnd()
    {
        using var client = _factory.CreateClient();

        // 1. Public policy endpoints return seeded Phase 5 records
        var catRes = await client.GetAsync("/api/v1/showtimes/ticket-categories");
        Assert.Equal(HttpStatusCode.OK, catRes.StatusCode);
        var categories = await catRes.Content.ReadFromJsonAsync<List<TicketCategoryDto>>();
        Assert.NotNull(categories);
        Assert.Contains(categories!, c => c.Code == "ADULT" && c.OnlineEnabled);
        Assert.Contains(categories!, c => c.Code == "STUDENT" && c.RequiresIdCheck);

        var policyRes = await client.GetAsync("/api/v1/showtimes/cancellation-policies");
        Assert.Equal(HttpStatusCode.OK, policyRes.StatusCode);
        var policies = await policyRes.Content.ReadFromJsonAsync<List<CancellationPolicyTierDto>>();
        Assert.NotNull(policies);
        Assert.True(policies!.Count >= 3);

        // 2. Authenticate as seeded customer
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("customer@cinerush.local", "Customer@123456"));
        loginRes.EnsureSuccessStatusCode();
        var auth = await loginRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // 3. Find a scheduled showtime with at least 1 available seat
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

        // 4. Hold seat -> Extend once succeeds (200) -> Second extend returns 409 Conflict
        var holdRes = await client.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        Assert.Equal(HttpStatusCode.OK, holdRes.StatusCode);

        var ext1 = await client.PostAsync($"/api/v1/showtimes/{showtimeId}/holds/extend", null);
        Assert.Equal(HttpStatusCode.OK, ext1.StatusCode);
        var extData = await ext1.Content.ReadFromJsonAsync<ExtendHoldResponse>();
        Assert.NotNull(extData);
        Assert.True(extData!.ExtendedMinutes > 0);

        var ext2 = await client.PostAsync($"/api/v1/showtimes/{showtimeId}/holds/extend", null);
        Assert.Equal(HttpStatusCode.Conflict, ext2.StatusCode);

        // 5. Create booking -> verify PriceBreakdownJson snapshot is persisted
        using var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
        {
            Content = JsonContent.Create(new CreateBookingRequest(showtimeId, [seatId], null))
        };
        createReq.Headers.Add("Idempotency-Key", $"phase5-{Guid.NewGuid():N}");
        var createRes = await client.SendAsync(createReq);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var booking = await createRes.Content.ReadFromJsonAsync<BookingDetailDto>();
        Assert.NotNull(booking);
        Assert.False(string.IsNullOrWhiteSpace(booking!.PriceBreakdownJson));
        Assert.Contains("vatIncluded", booking.PriceBreakdownJson!, StringComparison.OrdinalIgnoreCase);

        // 6. Cancel booking -> verify tiered refund amount & reason populated
        var cancelRes = await client.PostAsync($"/api/v1/bookings/{booking.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);
        var cancelled = await cancelRes.Content.ReadFromJsonAsync<BookingDetailDto>();
        Assert.NotNull(cancelled);
        Assert.Equal(BookingStatus.Cancelled, cancelled!.Status);
        Assert.NotNull(cancelled.RefundAmount);
        Assert.False(string.IsNullOrWhiteSpace(cancelled.CancellationReason));
    }

    [Fact]
    public async Task BulkShowtimeCancellation_CancelsAndRefundsConfirmedBookings_Idempotently()
    {
        Guid showtimeId;
        Guid seatId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var showtime = await db.Showtimes
                .AsNoTracking()
                .Where(s => s.Status == ShowtimeStatus.Scheduled && s.StartsAt > DateTimeOffset.UtcNow.AddHours(2))
                .OrderBy(s => s.StartsAt)
                .Skip(1)
                .FirstAsync();
            showtimeId = showtime.Id;

            seatId = await db.ShowtimeSeats
                .AsNoTracking()
                .Where(ss => ss.ShowtimeId == showtimeId && ss.Status == ShowtimeSeatStatus.Available)
                .Select(ss => ss.Id)
                .FirstAsync();
        }

        // Customer buys a confirmed ticket on that showtime
        using var customerClient = _factory.CreateClient();
        var custLogin = await customerClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("customer@cinerush.local", "Customer@123456"));
        var custAuth = await custLogin.Content.ReadFromJsonAsync<AuthTokenResponse>();
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", custAuth!.AccessToken);

        var holdRes = await customerClient.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        using var bookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
        {
            Content = JsonContent.Create(new CreateBookingRequest(showtimeId, [seatId], null))
        };
        bookReq.Headers.Add("Idempotency-Key", $"phase5-bulk-{Guid.NewGuid():N}");
        var bookRes = await customerClient.SendAsync(bookReq);
        bookRes.EnsureSuccessStatusCode();
        var booking = await bookRes.Content.ReadFromJsonAsync<BookingDetailDto>();

        using var payReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/checkout")
        {
            Content = JsonContent.Create(new CheckoutPaymentRequest(booking!.Id, "VietQR"))
        };
        payReq.Headers.Add("Idempotency-Key", $"phase5-pay-{Guid.NewGuid():N}");
        var payRes = await customerClient.SendAsync(payReq);
        payRes.EnsureSuccessStatusCode();

        // Invoke IShowtimeCancellationProcessor twice with same MessageId -> 1st cancels & refunds 100%, 2nd is idempotent skip
        var msg = new ShowtimeCancelledMessage(
            Guid.NewGuid(),
            showtimeId,
            "Bảo trì máy chiếu khẩn cấp",
            null,
            null,
            DateTimeOffset.UtcNow);

        using (var scope = _factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IShowtimeCancellationProcessor>();
            var first = await processor.ProcessAsync(msg);
            Assert.False(first.AlreadyProcessed);
            Assert.True(first.CancelledBookingsCount >= 1);
            Assert.True(first.TotalRefundedAmount >= booking.TotalAmount);

            var second = await processor.ProcessAsync(msg);
            Assert.True(second.AlreadyProcessed);
            Assert.Equal(0, second.CancelledBookingsCount);
        }
    }
}
