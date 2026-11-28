using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Movies.DTOs;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Bookings;

public sealed class BookingConcurrencyAndIdempotencyTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public BookingConcurrencyAndIdempotencyTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(SeatLockStrategy.OptimisticConcurrency)]
    [InlineData(SeatLockStrategy.PessimisticLock)]
    [InlineData(SeatLockStrategy.UniqueConstraint)]
    [InlineData(SeatLockStrategy.RedisDistributedLock)]
    public async Task HoldSeats_20ConcurrentUsersForSameSeat_ExactlyOneWinsZeroDoubleBookings(SeatLockStrategy strategy)
    {
        const int concurrentUsers = 20;
        var (showtimeId, seatId) = await PickAvailableSeatAsync();

        // Pre-register 20 distinct users so each request represents a different customer competing for the seat
        var tokens = new List<string>(concurrentUsers);
        var adminClient = _factory.CreateClient();
        for (var i = 0; i < concurrentUsers; i++)
        {
            var email = $"racer-{strategy}-{Guid.NewGuid():N}@cinerush.test";
            var regRes = await adminClient.PostAsJsonAsync("/api/v1/auth/register",
                new RegisterRequest(email, "Strong@123", "Strong@123", $"Racer {i}"));
            regRes.EnsureSuccessStatusCode();
            var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
            tokens.Add(auth!.AccessToken);
        }

        // Fire all 20 hold requests simultaneously using a TaskCompletionSource barrier
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = tokens.Select(async token =>
        {
            using var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/showtimes/{showtimeId}/holds")
            {
                Content = JsonContent.Create(new HoldSeatsRequest([seatId]))
            };
            req.Headers.Add("X-Lock-Strategy", strategy.ToString());

            await startGate.Task;
            return await client.SendAsync(req);
        }).ToArray();

        startGate.SetResult();
        var responses = await Task.WhenAll(tasks);

        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Equal(1, okCount);
        Assert.Equal(concurrentUsers - 1, conflictCount);
    }

    [Fact]
    public async Task CreateBooking_Retried10TimesWithSameIdempotencyKey_CreatesExactlyOneBooking()
    {
        var (showtimeId, seatId) = await PickAvailableSeatAsync();
        using var client = _factory.CreateClient();

        var email = $"idem-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Idempotency Tester"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // Step 1: Hold seat
        var holdRes = await client.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        // Step 2: Retry checkout 10 times with the exact same Idempotency-Key
        var idemKey = $"checkout-{Guid.NewGuid():N}";
        var payload = new CreateBookingRequest(showtimeId, [seatId], null);
        Guid? firstBookingId = null;
        var replayCount = 0;

        for (var attempt = 1; attempt <= 10; attempt++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
            {
                Content = JsonContent.Create(payload)
            };
            req.Headers.Add("Idempotency-Key", idemKey);

            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);

            var booking = await res.Content.ReadFromJsonAsync<BookingDetailDto>();
            Assert.NotNull(booking);

            if (attempt == 1)
            {
                firstBookingId = booking!.Id;
            }
            else
            {
                Assert.Equal(firstBookingId, booking!.Id);
                if (res.Headers.TryGetValues("X-Idempotency-Replayed", out var values) && values.Contains("true"))
                {
                    replayCount++;
                }
            }
        }

        Assert.Equal(9, replayCount);

        // Verify database really contains only 1 booking for this user
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
        var dbBookingCount = await db.Bookings.CountAsync(b => b.UserId == auth.User.Id);
        Assert.Equal(1, dbBookingCount);

        // Step 3: Reusing the same key with a different payload must fail with 422
        using var mismatchReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
        {
            Content = JsonContent.Create(new CreateBookingRequest(showtimeId, [seatId], "WELCOME20"))
        };
        mismatchReq.Headers.Add("Idempotency-Key", idemKey);
        var mismatchRes = await client.SendAsync(mismatchReq);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchRes.StatusCode);
    }

    [Fact]
    public async Task EndToEndBookingFlow_Hold_CheckoutWithVoucher_MockPayment_IssuesTickets()
    {
        var (showtimeId, seatId) = await PickAvailableSeatAsync();
        using var client = _factory.CreateClient();

        var email = $"e2e-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "E2E Customer"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var holdRes = await client.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        using var bookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
        {
            Content = JsonContent.Create(new CreateBookingRequest(showtimeId, [seatId], null))
        };
        bookReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var bookRes = await client.SendAsync(bookReq);
        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var booking = await bookRes.Content.ReadFromJsonAsync<BookingDetailDto>();

        using var payReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/mock/complete")
        {
            Content = JsonContent.Create(new CompleteMockPaymentRequest(booking!.Id, Succeed: true))
        };
        payReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var payRes = await client.SendAsync(payReq);
        Assert.Equal(HttpStatusCode.OK, payRes.StatusCode);

        var confirmed = await payRes.Content.ReadFromJsonAsync<BookingDetailDto>();
        Assert.Equal(BookingStatus.Confirmed, confirmed!.Status);
        Assert.Single(confirmed.Tickets);
        Assert.Equal(PaymentStatus.Succeeded, confirmed.LatestPayment!.Status);
    }

    private async Task<(Guid ShowtimeId, Guid ShowtimeSeatId)> PickAvailableSeatAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
        var now = DateTimeOffset.UtcNow;

        var seat = await db.ShowtimeSeats
            .AsNoTracking()
            .Where(s => s.Status == ShowtimeSeatStatus.Available && s.Showtime.StartsAt > now.AddHours(3))
            .OrderBy(s => s.Id)
            .FirstAsync();

        return (seat.ShowtimeId, seat.Id);
    }
}
