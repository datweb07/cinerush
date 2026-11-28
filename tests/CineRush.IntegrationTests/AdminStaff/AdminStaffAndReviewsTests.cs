using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Admin;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Reviews;
using CineRush.Application.Staff;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.AdminStaff;

public sealed class AdminStaffAndReviewsTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public AdminStaffAndReviewsTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RbacEnforcement_CustomerForbiddenFromAdminAndStaff_StaffForbiddenFromAdmin()
    {
        var customerToken = await LoginSeedUserAsync("customer@cinerush.local", "Customer@123456");
        var staffToken = await LoginSeedUserAsync("staff@cinerush.local", "Staff@123456");
        var adminToken = await LoginSeedUserAsync("admin@cinerush.local", "Admin@123456");

        using var client = _factory.CreateClient();

        // Customer blocked from Admin dashboard & Staff check-in
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/staff/checkin", new CheckInTicketRequest("TKT-X"))).StatusCode);

        // Staff allowed on System metrics, blocked from Admin dashboard
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/system/metrics-summary")).StatusCode);

        // Admin allowed everywhere
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/dashboard")).StatusCode);
    }

    [Fact]
    public async Task StaffQrCheckIn_ValidQrSucceedsOnce_DuplicateReturns409_TamperedHashReturns400()
    {
        var customerToken = await LoginSeedUserAsync("customer@cinerush.local", "Customer@123456");
        var staffToken = await LoginSeedUserAsync("staff@cinerush.local", "Staff@123456");

        var (showtimeId, seatId) = await PickAvailableSeatAsync();

        // 1. Customer buys a ticket
        using var customerClient = _factory.CreateClient();
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);

        var holdRes = await customerClient.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        holdRes.EnsureSuccessStatusCode();

        using var bookReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings")
        {
            Content = JsonContent.Create(new CreateBookingRequest(showtimeId, [seatId], null))
        };
        bookReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var bookRes = await customerClient.SendAsync(bookReq);
        bookRes.EnsureSuccessStatusCode();
        var booking = await bookRes.Content.ReadFromJsonAsync<BookingDetailDto>();

        using var payReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/mock/complete")
        {
            Content = JsonContent.Create(new CompleteMockPaymentRequest(booking!.Id, Succeed: true))
        };
        payReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var payRes = await customerClient.SendAsync(payReq);
        payRes.EnsureSuccessStatusCode();

        string ticketCode;
        string qrHash;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var ticket = await db.Tickets.AsNoTracking().FirstAsync(t => t.BookingId == booking.Id);
            ticketCode = ticket.TicketCode;
            qrHash = ticket.QrPayloadHash;
        }

        // 2. Staff scans tampered QR -> 400 Bad Request
        using var staffClient = _factory.CreateClient();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);

        var tamperedRes = await staffClient.PostAsJsonAsync("/api/v1/staff/checkin",
            new CheckInTicketRequest($"CINERUSH|{ticketCode}|0000000000tampered"));
        Assert.Equal(HttpStatusCode.BadRequest, tamperedRes.StatusCode);

        // 3. Staff scans valid QR -> 200 OK (CheckedIn)
        var validPayload = $"CINERUSH|{ticketCode}|{qrHash}";
        var okRes = await staffClient.PostAsJsonAsync("/api/v1/staff/checkin", new CheckInTicketRequest(validPayload));
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var checkIn = await okRes.Content.ReadFromJsonAsync<TicketCheckInResultDto>();
        Assert.Equal(TicketStatus.CheckedIn, checkIn!.Status);

        // 4. Re-scanning same QR -> 409 Conflict
        var dupRes = await staffClient.PostAsJsonAsync("/api/v1/staff/checkin", new CheckInTicketRequest(validPayload));
        Assert.Equal(HttpStatusCode.Conflict, dupRes.StatusCode);
    }

    [Fact]
    public async Task AdminMovieCrudAndCustomerReview_WorkEndToEnd()
    {
        var adminToken = await LoginSeedUserAsync("admin@cinerush.local", "Admin@123456");
        var customerToken = await LoginSeedUserAsync("customer@cinerush.local", "Customer@123456");

        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var slug = $"admin-test-movie-{Guid.NewGuid():N}";
        var createRes = await adminClient.PostAsJsonAsync("/api/v1/admin/movies", new AdminMovieRequest(
            "Admin Test Movie",
            slug,
            "Created during Phase 7 integration test.",
            "Test Director",
            "Actor One, Actor Two",
            115,
            DateOnly.FromDateTime(DateTime.UtcNow),
            MovieStatus.NowShowing,
            "T13",
            null));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<AdminMovieListItemDto>();

        // Customer posts a 5-star review on the newly created movie
        using var customerClient = _factory.CreateClient();
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);

        var reviewRes = await customerClient.PostAsJsonAsync($"/api/v1/movies/{created!.Id}/reviews",
            new UpsertReviewRequest(5, "Fantastic sound design and pacing!"));
        Assert.Equal(HttpStatusCode.OK, reviewRes.StatusCode);

        var reviewsListRes = await customerClient.GetAsync($"/api/v1/movies/{created.Id}/reviews");
        reviewsListRes.EnsureSuccessStatusCode();
        var summary = await reviewsListRes.Content.ReadFromJsonAsync<MovieReviewsSummaryDto>();
        Assert.Equal(1, summary!.TotalReviews);
        Assert.Equal(5.0, summary.AverageRating);

        // Cleanup movie via Admin DELETE
        var delRes = await adminClient.DeleteAsync($"/api/v1/admin/movies/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delRes.StatusCode);
    }

    private async Task<string> LoginSeedUserAsync(string email, string password)
    {
        using var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        res.EnsureSuccessStatusCode();
        var auth = await res.Content.ReadFromJsonAsync<AuthTokenResponse>();
        return auth!.AccessToken;
    }

    private async Task<(Guid ShowtimeId, Guid ShowtimeSeatId)> PickAvailableSeatAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
        var now = DateTimeOffset.UtcNow;

        var seat = await db.ShowtimeSeats
            .AsNoTracking()
            .Where(s => s.Status == ShowtimeSeatStatus.Available && s.Showtime.StartsAt > now.AddHours(3))
            .OrderByDescending(s => s.SeatId)
            .FirstAsync();

        return (seat.ShowtimeId, seat.Id);
    }
}
