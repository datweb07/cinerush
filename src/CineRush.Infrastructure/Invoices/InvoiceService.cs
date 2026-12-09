using System.Security.Cryptography;
using System.Text;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Wallet;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Invoices;

public sealed class InvoiceService : IInvoiceService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;

    public InvoiceService(CineRushDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<InvoiceDto> RequestVatInvoiceAsync(
        Guid userId,
        CreateInvoiceRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var booking = await _db.Bookings
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == request.BookingId, cancellationToken)
            ?? throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy đơn đặt vé.");

        if (booking.UserId != userId)
            throw new DomainException("BOOKING_FORBIDDEN", "Bạn không có quyền xuất hóa đơn cho đơn đặt vé này.");

        if (booking.Status != BookingStatus.Confirmed)
            throw new DomainException("INVOICE_BOOKING_NOT_CONFIRMED", "Chỉ hỗ trợ xuất hóa đơn VAT cho đơn hàng đã thanh toán thành công.");

        var windowRaw = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "Invoice.RequestWindowDays")
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);
        var windowDays = int.TryParse(windowRaw, out var days) && days > 0 ? days : 7;

        var baseDate = booking.ConfirmedAt ?? booking.CreatedAt;
        if (now - baseDate > TimeSpan.FromDays(windowDays))
            throw new DomainException("INVOICE_WINDOW_EXPIRED", $"Đã quá thời hạn {windowDays} ngày kể từ khi thanh toán để yêu cầu xuất hóa đơn VAT.");

        var existing = await _db.InvoiceRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.BookingId == booking.Id, cancellationToken);
        if (existing is not null)
            return Map(existing);

        var invoiceNo = $"INV-{now:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(3))}";
        var entity = new InvoiceRequest(
            booking.Id,
            userId,
            invoiceNo,
            request.TaxCode,
            request.CompanyName,
            request.CompanyAddress,
            request.RecipientEmail,
            booking.TotalAmount);

        _db.InvoiceRequests.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return Map(entity);
    }

    public async Task<InvoiceDto?> GetByBookingIdAsync(
        Guid bookingId,
        Guid userId,
        bool isStaffOrAdmin,
        CancellationToken cancellationToken = default)
    {
        var invoice = await _db.InvoiceRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.BookingId == bookingId, cancellationToken);

        if (invoice is null)
            return null;

        if (!isStaffOrAdmin && invoice.UserId != userId)
            throw new DomainException("BOOKING_FORBIDDEN", "Bạn không có quyền xem hóa đơn này.");

        return Map(invoice);
    }

    public async Task<(byte[] PdfBytes, string FileName)> GenerateReceiptPdfAsync(
        Guid bookingId,
        Guid userId,
        bool isStaffOrAdmin,
        CancellationToken cancellationToken = default)
    {
        var booking = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.ShowtimeSeats).ThenInclude(ss => ss.Seat)
            .Include(b => b.FoodItems)
            .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken)
            ?? throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy đơn đặt vé.");

        if (!isStaffOrAdmin && booking.UserId != userId)
            throw new DomainException("BOOKING_FORBIDDEN", "Bạn không có quyền tải biên nhận đơn này.");

        var invoice = await _db.InvoiceRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.BookingId == bookingId, cancellationToken);

        var seatCodes = string.Join(", ", booking.ShowtimeSeats.Select(s => s.Seat.SeatCode).OrderBy(c => c));
        var lines = new List<string>
        {
            "CINERUSH CINEMA - BIEN NHAN / HOA DON DIEN TU",
            "------------------------------------------------------------",
            $"Ma don hang: {booking.BookingCode}",
            $"Trang thai: {booking.Status}",
            $"Phim: {ToAsciiSafe(booking.Showtime.Movie.Title)}",
            $"Rap / Phong: {ToAsciiSafe(booking.Showtime.Auditorium.Cinema.Name)} - {ToAsciiSafe(booking.Showtime.Auditorium.Name)}",
            $"Suat chieu: {booking.Showtime.StartsAt.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy HH:mm}",
            $"Ghe: {seatCodes}",
            $"Tam tinh: {booking.SubtotalAmount:N0} VND",
            $"Giam gia: -{booking.DiscountAmount:N0} VND",
            $"Tong thanh toan (da gom VAT): {booking.TotalAmount:N0} VND"
        };

        if (invoice is not null)
        {
            lines.Add("------------------------------------------------------------");
            lines.Add($"So hoa don VAT: {invoice.InvoiceNumber}");
            lines.Add($"Ma so thue (MST): {invoice.TaxCode}");
            lines.Add($"Don vi: {ToAsciiSafe(invoice.CompanyName)}");
            lines.Add($"Dia chi: {ToAsciiSafe(invoice.CompanyAddress)}");
            lines.Add($"Email nhan: {invoice.RecipientEmail}");
        }

        var pdf = BuildMinimalValidPdf(lines);
        var fileName = invoice is not null
            ? $"CineRush-VAT-{invoice.InvoiceNumber}.pdf"
            : $"CineRush-Receipt-{booking.BookingCode}.pdf";

        return (pdf, fileName);
    }

    /// <summary>
    /// Generates a standards-compliant PDF 1.4 document with zero external paid dependencies.
    /// </summary>
    private static byte[] BuildMinimalValidPdf(IReadOnlyList<string> lines)
    {
        var content = new StringBuilder();
        content.AppendLine("BT");
        content.AppendLine("/F1 11 Tf");
        content.AppendLine("50 770 Td");
        content.AppendLine("16 TL");
        foreach (var line in lines)
        {
            var escaped = line.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
            content.AppendLine($"({escaped}) Tj T*");
        }
        content.AppendLine("ET");

        var streamBytes = Encoding.ASCII.GetBytes(content.ToString());
        using var ms = new MemoryStream();
        using var sw = new StreamWriter(ms, Encoding.ASCII, leaveOpen: true);

        var offsets = new List<long>();
        void WriteObj(int id, string body)
        {
            sw.Flush();
            offsets.Add(ms.Position);
            sw.Write($"{id} 0 obj\n{body}\nendobj\n");
        }

        sw.Write("%PDF-1.4\n");
        WriteObj(1, "<< /Type /Catalog /Pages 2 0 R >>");
        WriteObj(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        WriteObj(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>");
        WriteObj(4, $"<< /Length {streamBytes.Length} >>\nstream\n{Encoding.ASCII.GetString(streamBytes)}endstream");
        WriteObj(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        sw.Flush();
        var xrefPos = ms.Position;
        sw.Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            sw.Write($"{offset:D10} 00000 n \n");
        }
        sw.Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
        sw.Flush();

        return ms.ToArray();
    }

    private static string ToAsciiSafe(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var normalized = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch == 'đ' ? 'd' : ch == 'Đ' ? 'D' : ch <= 127 ? ch : ' ');
            }
        }
        return sb.ToString();
    }

    private static InvoiceDto Map(InvoiceRequest i) => new(
        i.Id,
        i.BookingId,
        i.InvoiceNumber,
        i.TaxCode,
        i.CompanyName,
        i.CompanyAddress,
        i.RecipientEmail,
        i.TotalAmount,
        i.Status,
        i.CreatedAt);
}
