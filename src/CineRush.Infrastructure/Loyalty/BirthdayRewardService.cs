using System.Security.Cryptography;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Application.Wallet;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.Loyalty;

public sealed class BirthdayRewardService : IBirthdayRewardService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly INotificationService _notificationService;
    private readonly ILogger<BirthdayRewardService> _logger;

    public BirthdayRewardService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        INotificationService notificationService,
        ILogger<BirthdayRewardService> logger)
    {
        _db = db;
        _clock = clock;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task<int> ProcessMonthlyBirthdayRewardsAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var currentMonth = now.Month;
        var currentYear = now.Year;

        var discountRaw = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "Loyalty.BirthdayDiscountPercent")
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);
        var discountPct = decimal.TryParse(discountRaw, out var d) && d > 0 && d <= 100 ? d : 30m;

        var alreadyRewardedUserIds = (await _db.BirthdayRewards
            .AsNoTracking()
            .Where(r => r.RewardYear == currentYear)
            .Select(r => r.UserId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var birthdayUsers = await _db.Users
            .AsNoTracking()
            .Where(u => u.DateOfBirth != null && u.DateOfBirth.Value.Month == currentMonth)
            .Select(u => new { u.Id, u.FullName })
            .ToListAsync(cancellationToken);

        var issuedCount = 0;
        foreach (var user in birthdayUsers)
        {
            if (alreadyRewardedUserIds.Contains(user.Id))
                continue;

            var code = $"BDAY{currentYear}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(3))}";
            var voucher = new Voucher(
                code,
                DiscountType.Percentage,
                discountPct,
                minOrderAmount: 0m,
                maxDiscountAmount: 100_000m,
                usageLimit: 1,
                validFrom: now,
                validTo: now.AddDays(30));
            voucher.ConfigureConditions(maxUsesPerUser: 1, stackableWithPoints: true);

            _db.Vouchers.Add(voucher);
            _db.UserVouchers.Add(new UserVoucher(user.Id, voucher.Id, now));
            _db.BirthdayRewards.Add(new BirthdayReward(user.Id, currentYear, voucher.Id, voucher.Code, now));

            await _db.SaveChangesAsync(cancellationToken);

            await _notificationService.CreateAsync(
                user.Id,
                "BirthdayReward",
                "Chúc mừng sinh nhật từ CineRush!",
                $"CineRush tặng bạn mã ưu đãi {voucher.Code} giảm {discountPct:0}% (tối đa 100.000 đ) trong tháng sinh nhật.",
                "/Vouchers",
                cancellationToken);

            issuedCount++;
        }

        if (issuedCount > 0)
        {
            _logger.LogInformation("Issued {Count} monthly birthday rewards for {Year}-{Month:D2}.", issuedCount, currentYear, currentMonth);
        }

        return issuedCount;
    }
}

public sealed class BirthdayRewardBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BirthdayRewardBackgroundService> _logger;

    public BirthdayRewardBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<BirthdayRewardBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<IBirthdayRewardService>();
                await svc.ProcessMonthlyBirthdayRewardsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "BirthdayRewardBackgroundService iteration failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
