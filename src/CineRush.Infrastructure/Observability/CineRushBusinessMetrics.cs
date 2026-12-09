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
    private readonly Counter<long> _seat3dOpens;
    private readonly Counter<long> _seat3dPovPreviews;
    private readonly Counter<long> _seat3dFallbacks;

    public CineRushBusinessMetrics()
    {
        var meter = new Meter(MeterName, "1.0.0");
        _bookingsConfirmed = meter.CreateCounter<long>("cinerush_bookings_confirmed_total", description: "Total confirmed ticket bookings");
        _revenueVnd = meter.CreateCounter<double>("cinerush_revenue_vnd_total", unit: "VND", description: "Cumulative confirmed booking revenue in VND");
        _posSales = meter.CreateCounter<long>("cinerush_pos_sales_total", description: "Total counter POS ticket sales");
        _loyaltyRedemptions = meter.CreateCounter<long>("cinerush_loyalty_redemptions_total", description: "Total loyalty point redemptions");
        _ticketCheckIns = meter.CreateCounter<long>("cinerush_checkins_total", description: "Total QR check-in attempts");
        _seat3dOpens = meter.CreateCounter<long>("cinerush_seat3d_opens_total", description: "Total times 3D auditorium view was opened");
        _seat3dPovPreviews = meter.CreateCounter<long>("cinerush_seat3d_pov_previews_total", description: "Total 3D seat POV preview actions");
        _seat3dFallbacks = meter.CreateCounter<long>("cinerush_seat3d_fallbacks_total", description: "Total 3D to 2D fallback occurrences");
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

    public void RecordSeat3dOpen() => _seat3dOpens.Add(1);
    public void RecordSeat3dPovPreview() => _seat3dPovPreviews.Add(1);
    public void RecordSeat3dFallback(string reason) =>
        _seat3dFallbacks.Add(1, new KeyValuePair<string, object?>("reason", string.IsNullOrWhiteSpace(reason) ? "unknown" : reason));
}
