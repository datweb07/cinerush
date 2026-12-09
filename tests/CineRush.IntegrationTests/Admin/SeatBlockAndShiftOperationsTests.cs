using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Admin;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Admin;

public sealed class SeatBlockAndShiftOperationsTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public SeatBlockAndShiftOperationsTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SeatBlock_SalesLock_ExtendedReport_CinemaRbac_And_PosShift_WorkEndToEnd()
    {
        // Authenticate Admin, Staff, Customer
        using var adminClient = _factory.CreateClient();
        var adminAuth = await (await adminClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("admin@cinerush.local", "Admin@123456"))).Content.ReadFromJsonAsync<AuthTokenResponse>();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth!.AccessToken);

        using var staffClient = _factory.CreateClient();
        var staffAuth = await (await staffClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("staff@cinerush.local", "Staff@123456"))).Content.ReadFromJsonAsync<AuthTokenResponse>();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffAuth!.AccessToken);

        using var customerClient = _factory.CreateClient();
        var custAuth = await (await customerClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("customer@cinerush.local", "Customer@123456"))).Content.ReadFromJsonAsync<AuthTokenResponse>();
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", custAuth!.AccessToken);

        Guid cinemaId;
        Guid showtimeId;
        Guid seatId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var st = await db.Showtimes
                .AsNoTracking()
                .Include(s => s.Auditorium)
                .Where(s => s.Status == ShowtimeStatus.Scheduled && s.StartsAt > DateTimeOffset.UtcNow.AddHours(3))
                .OrderByDescending(s => s.StartsAt)
                .FirstAsync();
            showtimeId = st.Id;
            cinemaId = st.Auditorium.CinemaId;
            seatId = await db.ShowtimeSeats
                .AsNoTracking()
                .Where(ss => ss.ShowtimeId == showtimeId && ss.Status == ShowtimeSeatStatus.Available)
                .Select(ss => ss.Id)
                .FirstAsync();
        }

        // 1. Admin blocks seat -> Customer hold rejected -> Admin unblocks seat
        var blockRes = await adminClient.PostAsJsonAsync($"/api/v1/admin/ops/showtimes/{showtimeId}/seat-blocks",
            new BlockSeatRequest(seatId, "Maintenance", "Test block"));
        Assert.Equal(HttpStatusCode.OK, blockRes.StatusCode);
        var blockDto = await blockRes.Content.ReadFromJsonAsync<SeatBlockDto>();
        Assert.NotNull(blockDto);

        var blockedHold = await customerClient.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        Assert.Equal(HttpStatusCode.BadRequest, blockedHold.StatusCode);

        var unblockRes = await adminClient.DeleteAsync($"/api/v1/admin/ops/seat-blocks/{blockDto!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, unblockRes.StatusCode);

        // 2. Admin locks sales -> Customer hold rejected -> Admin unlocks sales
        var lockRes = await adminClient.PostAsync($"/api/v1/admin/ops/showtimes/{showtimeId}/toggle-sales-lock", null);
        Assert.Equal(HttpStatusCode.OK, lockRes.StatusCode);

        var lockedHold = await customerClient.PostAsJsonAsync($"/api/v1/showtimes/{showtimeId}/holds", new HoldSeatsRequest([seatId]));
        Assert.Equal(HttpStatusCode.BadRequest, lockedHold.StatusCode);

        var unlockRes = await adminClient.PostAsync($"/api/v1/admin/ops/showtimes/{showtimeId}/toggle-sales-lock", null);
        Assert.Equal(HttpStatusCode.OK, unlockRes.StatusCode);

        // 3. Extended report JSON & Excel export
        var repRes = await adminClient.GetAsync("/api/v1/admin/ops/reports/extended");
        Assert.Equal(HttpStatusCode.OK, repRes.StatusCode);
        var excelRes = await adminClient.GetAsync("/api/v1/admin/ops/reports/excel");
        Assert.Equal(HttpStatusCode.OK, excelRes.StatusCode);

        // 4. Cinema-scoped staff assignment
        var assignRes = await adminClient.PostAsJsonAsync("/api/v1/admin/ops/cinema-assignments",
            new AssignCinemaStaffRequest(staffAuth.User.Id, cinemaId, "CinemaManager"));
        Assert.Equal(HttpStatusCode.OK, assignRes.StatusCode);

        // 5. Staff opens & closes POS cash shift with reconciliation
        var openShiftRes = await staffClient.PostAsJsonAsync("/api/v1/staff/shifts/open",
            new OpenCashShiftRequest(cinemaId, 500_000m));
        Assert.Equal(HttpStatusCode.OK, openShiftRes.StatusCode);
        var shift = await openShiftRes.Content.ReadFromJsonAsync<CashShiftDto>();
        Assert.Equal("Open", shift!.Status);

        var closeShiftRes = await staffClient.PostAsJsonAsync($"/api/v1/staff/shifts/{shift.Id}/close",
            new CloseCashShiftRequest(500_000m, "Khớp sổ cuối ca"));
        Assert.Equal(HttpStatusCode.OK, closeShiftRes.StatusCode);
        var closedShift = await closeShiftRes.Content.ReadFromJsonAsync<CashShiftDto>();
        Assert.Equal("Closed", closedShift!.Status);
        Assert.Equal(0m, closedShift.Variance);
    }
}
