using System.Diagnostics.Metrics;

namespace CineRush.Infrastructure.Observability;

/// <summary>
/// Custom business metrics exported via OpenTelemetry / Prometheus (/metrics).
/// </summary>
public sealed class CineRushBusinessMetrics
{
    public const string MeterName = "CineRush.Business";

    private readonly Counter<long> _bookingsConfirmed;
    private readonly Counter<double> _revenueVnd;
    private readonly Counter<long> _posSales;
    private readonly Counter<long> _loyaltyRedemptions;
    private readonly Counter<long> _ticketCheckIns;

    public CineRushBusinessMetrics()
    {
        var meter = new Meter(MeterName, "1.0.0");
        _bookingsConfirmed = meter.CreateCounter<long>("cinerush_bookings_confirmed_total", description: "Total confirmed ticket bookings");
        _revenueVnd = meter.CreateCounter<double>("cinerush_revenue_vnd_total", unit: "VND", description: "Cumulative confirmed booking revenue in VND");
        _posSales = meter.CreateCounter<long>("cinerush_pos_sales_total", description: "Total counter POS ticket sales");
        _loyaltyRedemptions = meter.CreateCounter<long>("cinerush_loyalty_redemptions_total", description: "Total loyalty point redemptions");
        _ticketCheckIns = meter.CreateCounter<long>("cinerush_checkins_total", description: "Total QR check-in attempts");
    }

    public void RecordBookingConfirmed(decimal totalAmountVnd, string channel = "online")
    {
        _bookingsConfirmed.Add(1, new KeyValuePair<string, object?>("channel", channel));
        _revenueVnd.Add((double)totalAmountVnd, new KeyValuePair<string, object?>("channel", channel));
    }

    public void RecordPosSale() => _posSales.Add(1);
    public void RecordLoyaltyRedemption() => _loyaltyRedemptions.Add(1);
    public void RecordTicketCheckIn(bool success) =>
        _ticketCheckIns.Add(1, new KeyValuePair<string, object?>("result", success ? "valid" : "rejected"));
}
