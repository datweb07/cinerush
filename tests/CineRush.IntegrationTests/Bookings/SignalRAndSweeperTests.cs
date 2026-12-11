using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Bookings;

public sealed class SignalRAndSweeperTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public SignalRAndSweeperTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SeatHub_WhenUserHoldsSeat_ConnectedViewerReceivesSeatsUpdatedInRealtime()
    {
        var (showtimeId, seatId) = await PickAvailableSeatAsync();

        var receivedTcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/seats"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
            })
            .Build();

        connection.On<JsonElement>("SeatsUpdated", payload => receivedTcs.TrySetResult(payload));

        await connection.StartAsync();
        await connection.InvokeAsync("JoinShowtime", showtimeId);

        // Register a customer and hold the seat through the REST API
        using var client = _factory.CreateClient();
        var email = $"signalr-{Guid.NewGuid():N}@cinerush.test";
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "SignalR Tester"));
        reg.EnsureSuccessStatusCode();
        var auth = await reg.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var holdRes = await client.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        // Connected viewer must receive realtime SeatsUpdated broadcast without page refresh
        var payload = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(showtimeId.ToString(), payload.GetProperty("showtimeId").GetString());

        var firstChange = payload.GetProperty("changes")[0];
        Assert.Equal(seatId.ToString(), firstChange.GetProperty("showtimeSeatId").GetString());
        Assert.Equal("Held", firstChange.GetProperty("status").GetString());
        Assert.Equal("Held", firstChange.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task SeatHoldSweeper_ReleasesExpiredHoldsAndExpiresPendingBookings()
    {
        var (showtimeId, seatId) = await PickAvailableSeatAsync();

        using var client = _factory.CreateClient();
        var email = $"sweeper-{Guid.NewGuid():N}@cinerush.test";
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Sweeper Tester"));
        reg.EnsureSuccessStatusCode();
        var auth = await reg.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var holdRes = await client.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        using var bookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
        {
            Content = JsonContent.Create(new CreateBookingRequest(showtimeId, [seatId], null))
        };
        bookReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var bookRes = await client.SendAsync(bookReq);
        bookRes.EnsureSuccessStatusCode();
        var booking = await bookRes.Content.ReadFromJsonAsync<BookingDetailDto>();

        // Fast-forward expiration timestamps into the past (simulating 8-min expiry during cold start)
        var past = DateTimeOffset.UtcNow.AddMinutes(-2);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            await db.ShowtimeSeats
                .Where(s => s.Id == seatId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.HoldExpiresAt, past));
            await db.Bookings
                .Where(b => b.Id == booking!.Id)
                .ExecuteUpdateAsync(b => b.SetProperty(x => x.ExpiresAt, past));

            var sweeper = scope.ServiceProvider.GetRequiredService<ISeatHoldSweeper>();
            var result = await sweeper.SweepExpiredHoldsAsync();

            Assert.True(result.ReleasedSeatCount >= 1);
            Assert.True(result.ExpiredBookingCount >= 1);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var seat = await db.ShowtimeSeats.AsNoTracking().FirstAsync(s => s.Id == seatId);
            var updatedBooking = await db.Bookings.AsNoTracking().FirstAsync(b => b.Id == booking!.Id);

            Assert.Equal(ShowtimeSeatStatus.Available, seat.Status);
            Assert.Null(seat.HeldByUserId);
            Assert.Null(seat.HoldExpiresAt);
            Assert.Equal(BookingStatus.Expired, updatedBooking.Status);
        }
    }

    private async Task<(Guid ShowtimeId, Guid ShowtimeSeatId)> PickAvailableSeatAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
        var now = DateTimeOffset.UtcNow;

        var seat = await db.ShowtimeSeats
            .AsNoTracking()
            .Where(s => s.Status == ShowtimeSeatStatus.Available && s.Showtime.StartsAt > now.AddHours(3))
            .OrderByDescending(s => s.Id)
            .FirstAsync();

        return (seat.ShowtimeId, seat.Id);
    }
}
