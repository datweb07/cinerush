using CineRush.Domain.Common;
using CineRush.Domain.Entities;

namespace CineRush.UnitTests.Domain;

public sealed class PricingRuleAndAuditLogTests
{
    [Fact]
    public void PricingRule_AppliesTo_ChecksWeekendAndHourBounds()
    {
        var rule = new PricingRule("Cuối tuần giờ vàng", weekendOnly: true, startHour: 18, endHour: 23, multiplier: 1.2m, flatAdjustment: 5_000m, priority: 10);

        // Saturday 19:00 -> matches
        var satEvening = new DateTimeOffset(2026, 12, 5, 19, 0, 0, TimeSpan.FromHours(7));
        Assert.Equal(DayOfWeek.Saturday, satEvening.DayOfWeek);
        Assert.True(rule.AppliesTo(satEvening));
        Assert.Equal(125_000m, rule.CalculateAdjustedPrice(100_000m));

        // Saturday 14:00 -> outside hour range
        var satAfternoon = new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.FromHours(7));
        Assert.False(rule.AppliesTo(satAfternoon));

        // Monday 19:00 -> not weekend
        var monEvening = new DateTimeOffset(2026, 12, 7, 19, 0, 0, TimeSpan.FromHours(7));
        Assert.False(rule.AppliesTo(monEvening));

        // Inactive rule -> never applies
        rule.SetActive(false, DateTimeOffset.UtcNow);
        Assert.False(rule.AppliesTo(satEvening));
    }

    [Fact]
    public void PricingRule_CalculateAdjustedPrice_ClampsAtZero()
    {
        var discountRule = new PricingRule("Happy Morning", weekendOnly: false, startHour: 8, endHour: 11, multiplier: 0.5m, flatAdjustment: -100_000m);
        Assert.Equal(0m, discountRule.CalculateAdjustedPrice(80_000m));
    }

    [Fact]
    public void AuditLog_ValidatesRequiredFields_AndDefaultsActor()
    {
        Assert.Throws<DomainException>(() => new AuditLog(null, "admin@test", " ", "Movie", "1", "Summary"));
        Assert.Throws<DomainException>(() => new AuditLog(null, "admin@test", "Movie.Create", "", "1", "Summary"));

        var log = new AuditLog(null, " ", "Movie.Create", "Movie", "123", "Created movie");
        Assert.Equal("system", log.ActorEmail);
        Assert.Equal("Movie.Create", log.Action);
    }
}
