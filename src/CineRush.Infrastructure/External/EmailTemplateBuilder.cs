using System.Net;

namespace CineRush.Infrastructure.External;

/// <summary>
/// Branded, responsive HTML email templates for all CineRush customer transactional emails.
/// </summary>
public static class EmailTemplateBuilder
{
    public static string BuildBrandedLayout(string title, string bodyHtml)
    {
        var safeTitle = WebUtility.HtmlEncode(title);
        return $"""
            <!DOCTYPE html>
            <html lang="vi">
            <head><meta charset="utf-8" /><title>{safeTitle}</title></head>
            <body style="margin:0;padding:24px;background:#0f1115;font-family:Arial,Helvetica,sans-serif;color:#1f2937;">
              <div style="max-width:600px;margin:0 auto;background:#ffffff;border-radius:12px;overflow:hidden;border:1px solid #e5e7eb;">
                <div style="background:#111318;padding:20px 24px;border-bottom:3px solid #e50914;">
                  <span style="font-size:22px;font-weight:800;color:#ffffff;letter-spacing:-0.5px;">Cine<span style="color:#e50914;">Rush</span></span>
                  <span style="float:right;color:#9ca3af;font-size:12px;line-height:28px;">Hệ thống rạp chiếu phim</span>
                </div>
                <div style="padding:24px;line-height:1.6;font-size:14px;">
                  <h2 style="margin-top:0;color:#111318;font-size:18px;">{safeTitle}</h2>
                  {bodyHtml}
                </div>
                <div style="background:#f9fafb;padding:16px 24px;font-size:12px;color:#6b7280;border-top:1px solid #e5e7eb;">
                  Email tự động từ <strong>CineRush Cinema</strong> &bull; Hotline: 1900 6868 &bull; hotro@cinerush.vn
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
              <a href="{verifyUrl}" style="background:#e50914;color:#ffffff;padding:12px 24px;border-radius:8px;text-decoration:none;font-weight:bold;">Xác minh email</a>
            </p>
            <p style="color:#6b7280;font-size:12px;">Nếu bạn không tạo tài khoản này, vui lòng bỏ qua email.</p>
            """;
        return BuildBrandedLayout("Xác minh địa chỉ email CineRush", body);
    }

    public static string BuildPasswordReset(string fullName, string resetUrl)
    {
        var body = $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Chúng tôi nhận được yêu cầu đặt lại mật khẩu. Nhấn vào nút bên dưới để tạo mật khẩu mới:</p>
            <p style="margin:24px 0;">
              <a href="{resetUrl}" style="background:#e50914;color:#ffffff;padding:12px 24px;border-radius:8px;text-decoration:none;font-weight:bold;">Đặt lại mật khẩu</a>
            </p>
            <p style="color:#6b7280;font-size:12px;">Liên kết chỉ có hiệu lực trong thời gian ngắn. Nếu bạn không yêu cầu, hãy bỏ qua.</p>
            """;
        return BuildBrandedLayout("Yêu cầu đặt lại mật khẩu", body);
    }

    public static string BuildShowtimeReminder2h(string fullName, string bookingCode, string movieTitle, string cinemaName, string auditoriumName, DateTimeOffset startsAt, string seatCodes)
    {
        var body = $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Suất chiếu của bạn sắp bắt đầu trong khoảng <strong>2 giờ nữa</strong>! Hãy đến rạp sớm 15 phút để check-in thuận tiện nhé.</p>
            <div style="background:#f3f4f6;border-radius:8px;padding:14px 16px;margin:16px 0;">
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
            <p>Số tiền hoàn dự kiến: <strong style="color:#e50914;">{refundAmount:N0} đ</strong> sẽ được hoàn về phương thức thanh toán ban đầu theo quy định.</p>
            """;
        return BuildBrandedLayout($"Xác nhận hủy & hoàn tiền đơn {bookingCode}", body);
    }
}
