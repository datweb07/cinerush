using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Messaging;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace CineRush.IntegrationTests.Messaging;

public sealed class RabbitMqConsumerTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public RabbitMqConsumerTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PaymentConfirmed_PublishesToRabbitMq_ConsumerGeneratesQrAndRecordsProcessedMessage()
    {
        var (showtimeId, seatId) = await PickAvailableSeatAsync();
        using var client = _factory.CreateClient();

        var email = $"rmq-e2e-{Guid.NewGuid():N}@cinerush.test";
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "RabbitMQ Tester"));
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

        using var payReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/mock/complete")
        {
            Content = JsonContent.Create(new CompleteMockPaymentRequest(booking!.Id, Succeed: true))
        };
        payReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var payRes = await client.SendAsync(payReq);
        payRes.EnsureSuccessStatusCode();

        // Poll until background RabbitMQ consumer attaches the generated QR PNG URL
        string? qrImageUrl = null;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var ticket = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.BookingId == booking.Id);
            if (ticket is not null && !string.IsNullOrWhiteSpace(ticket.QrImageUrl))
            {
                qrImageUrl = ticket.QrImageUrl;
                break;
            }
            await Task.Delay(150);
        }

        Assert.NotNull(qrImageUrl);
        Assert.StartsWith("data:image/png;base64,", qrImageUrl);
    }

    [Fact]
    public async Task IdempotentConsumer_DuplicateMessageId_SkipsSecondExecution()
    {
        var (showtimeId, seatId) = await PickAvailableSeatAsync();
        using var client = _factory.CreateClient();

        var email = $"rmq-idem-{Guid.NewGuid():N}@cinerush.test";
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Idem Consumer Tester"));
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

        var message = new BookingConfirmedMessage(Guid.NewGuid(), booking!.Id, auth.User.Id, DateTimeOffset.UtcNow);

        using var scope = _factory.Services.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<IBookingPostConfirmationProcessor>();
        var metrics = scope.ServiceProvider.GetRequiredService<IQueueMetricsTracker>();

        var skippedBefore = metrics.GetSnapshot().DuplicateSkippedCount;
        var first = await processor.ProcessAsync(message);
        var second = await processor.ProcessAsync(message);
        var skippedAfter = metrics.GetSnapshot().DuplicateSkippedCount;

        Assert.True(first);
        Assert.False(second);
        Assert.True(skippedAfter > skippedBefore);
    }

    [Fact]
    public async Task PoisonMessage_ExhaustsRetries_RoutesToDeadLetterQueue()
    {
        // Trigger host initialization
        using var client = _factory.CreateClient();
        _ = await client.GetAsync("/health/live");

        var publisher = _factory.Services.GetRequiredService<IRabbitMqMessagePublisher>();
        var metrics = _factory.Services.GetRequiredService<IQueueMetricsTracker>();
        var dlqBefore = metrics.GetSnapshot().DeadLetteredCount;

        var poisonMessage = new BookingConfirmedMessage(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            SimulateFailure: true);

        await publisher.PublishRawAsync(poisonMessage);

        // Wait for 1 initial + 3 retries (50ms/100ms/200ms) -> NACK(requeue=false) -> DLQ
        var dlqCount = 0u;
        var factory = new ConnectionFactory { Uri = new Uri(_factory.RabbitMqConnectionString) };
        await using var conn = await factory.CreateConnectionAsync();
        await using var ch = await conn.CreateChannelAsync();
        await RabbitMqBookingConfirmedPublisher.DeclareTopologyAsync(ch, CancellationToken.None);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(25);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var info = await ch.QueueDeclarePassiveAsync(RabbitMqTopology.DeadLetterQueueName);
            if (info.MessageCount >= 1 && metrics.GetSnapshot().DeadLetteredCount > dlqBefore)
            {
                dlqCount = info.MessageCount;
                break;
            }
            await Task.Delay(200);
        }

        Assert.True(dlqCount >= 1, "Expected poison message to land in cinerush.booking.confirmed.dlq");
        Assert.True(metrics.GetSnapshot().RetriesAttempted >= 3);
    }

    private async Task<(Guid ShowtimeId, Guid ShowtimeSeatId)> PickAvailableSeatAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
        var now = DateTimeOffset.UtcNow;

        var seat = await db.ShowtimeSeats
            .AsNoTracking()
            .Where(s => s.Status == ShowtimeSeatStatus.Available && s.Showtime.StartsAt > now.AddHours(3))
            .OrderBy(s => s.SeatId)
            .FirstAsync();

        return (seat.ShowtimeId, seat.Id);
    }
}
