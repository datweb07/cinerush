using System.Net;

namespace CineRush.Infrastructure.External;

/// <summary>
/// Branded, responsive HTML email templates for all CineRush customer transactional emails.
/// </summary>
public static class EmailTemplateBuilder
{
    public static string BuildBrandedLayout(string title, string bodyHtml, string? unsubscribeUrl = null)
    {
        var safeTitle = WebUtility.HtmlEncode(title);
        var unsubHtml = string.IsNullOrWhiteSpace(unsubscribeUrl)
            ? string.Empty
            : $" &bull; <a href=\"{unsubscribeUrl}\" style=\"color:#134bce;text-decoration:underline;\">Hủy đăng ký nhận tin khuyến mãi</a>";

        return $"""
            <!DOCTYPE html>
            <html lang="vi">
            <head><meta charset="utf-8" /><title>{safeTitle}</title></head>
            <body style="margin:0;padding:24px;background:#f5f6f8;font-family:'Be Vietnam Pro',Arial,Helvetica,sans-serif;color:#0a0a0a;">
              <div style="max-width:600px;margin:0 auto;background:#fdfdfd;border-radius:16px;overflow:hidden;border:1px solid #e2e5eb;">
                <div style="background:#fdfdfd;padding:20px 24px;border-bottom:2px solid #134bce;">
                  <span style="font-size:20px;font-weight:600;color:#0a0a0a;letter-spacing:-0.4px;">CineRush</span>
                  <span style="float:right;color:#525866;font-size:12px;line-height:26px;">Hệ thống rạp chiếu phim</span>
                </div>
                <div style="padding:24px;line-height:1.6;font-size:15px;color:#0a0a0a;">
                  <h2 style="margin-top:0;color:#0a0a0a;font-size:20px;font-weight:500;">{safeTitle}</h2>
                  {bodyHtml}
                </div>
                <div style="background:#f5f6f8;padding:16px 24px;font-size:12px;color:#525866;border-top:1px solid #e2e5eb;">
                  Email tự động từ <strong>CineRush</strong> &bull; Hotline: 1900 6868 &bull; hotro@cinerush.vn{unsubHtml}
                </div>
              </div>
            </body>
            </html>
            """;
    }

    public static string BuildEmailVerification(string fullName, string verifyUrl)
    {
        var body = $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Cảm ơn bạn đã đăng ký thành viên CineRush. Nhấn nút bên dưới để xác minh địa chỉ email của bạn:</p>
            <p style="margin:24px 0;">
              <a href="{verifyUrl}" style="background:#0a0a0a;color:#fdfdfd;padding:12px 24px;border-radius:999px;text-decoration:none;font-weight:500;">Xác minh email</a>
            </p>
            <p style="color:#525866;font-size:12px;">Nếu bạn không tạo tài khoản này, vui lòng bỏ qua email.</p>
            """;
        return BuildBrandedLayout("Xác minh địa chỉ email CineRush", body);
    }

    public static string BuildPasswordReset(string fullName, string resetUrl)
    {
        var body = $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Chúng tôi nhận được yêu cầu đặt lại mật khẩu. Nhấn vào nút bên dưới để tạo mật khẩu mới:</p>
            <p style="margin:24px 0;">
              <a href="{resetUrl}" style="background:#0a0a0a;color:#fdfdfd;padding:12px 24px;border-radius:999px;text-decoration:none;font-weight:500;">Đặt lại mật khẩu</a>
            </p>
            <p style="color:#525866;font-size:12px;">Liên kết chỉ có hiệu lực trong thời gian ngắn. Nếu bạn không yêu cầu, hãy bỏ qua.</p>
            """;
        return BuildBrandedLayout("Yêu cầu đặt lại mật khẩu", body);
    }

    public static string BuildShowtimeReminder2h(string fullName, string bookingCode, string movieTitle, string cinemaName, string auditoriumName, DateTimeOffset startsAt, string seatCodes)
    {
        var body = $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Suất chiếu của bạn sắp bắt đầu trong khoảng <strong>2 giờ nữa</strong>! Hãy đến rạp sớm 15 phút để check-in thuận tiện nhé.</p>
            <div style="background:#f5f6f8;border:1px solid #e2e5eb;border-radius:12px;padding:14px 16px;margin:16px 0;">
              <div><strong>Phim:</strong> {WebUtility.HtmlEncode(movieTitle)}</div>
              <div><strong>Rạp:</strong> {WebUtility.HtmlEncode(cinemaName)} ({WebUtility.HtmlEncode(auditoriumName)})</div>
              <div><strong>Giờ chiếu:</strong> {startsAt.ToLocalTime():HH:mm dd/MM/yyyy}</div>
              <div><strong>Ghế:</strong> {WebUtility.HtmlEncode(seatCodes)}</div>
              <div><strong>Mã đơn:</strong> <code>{WebUtility.HtmlEncode(bookingCode)}</code></div>
            </div>
            <p>Chúc bạn có trải nghiệm xem phim thật tuyệt vời tại CineRush!</p>
            """;
        return BuildBrandedLayout($"Nhắc lịch xem phim: {movieTitle}", body);
    }

    public static string BuildRefundConfirmation(string fullName, string bookingCode, string movieTitle, decimal refundAmount)
    {
        var body = $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Đơn đặt vé <strong>{WebUtility.HtmlEncode(bookingCode)}</strong> cho phim <strong>{WebUtility.HtmlEncode(movieTitle)}</strong> đã được hủy thành công.</p>
            <p>Số tiền hoàn dự kiến: <strong style="color:#137333;">{refundAmount:N0} đ</strong> sẽ được hoàn về phương thức thanh toán ban đầu theo quy định.</p>
            """;
        return BuildBrandedLayout($"Xác nhận hủy & hoàn tiền đơn {bookingCode}", body);
    }
}
