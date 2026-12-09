using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class ContactMessage : BaseEntity
{
    public string FullName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string? PhoneNumber { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public string Status { get; private set; } = "New";
    public string? AdminReply { get; private set; }
    public DateTimeOffset? RepliedAt { get; private set; }
    public string? TicketCode { get; private set; }
    public Guid? UserId { get; private set; }

    private ContactMessage() { }

    public ContactMessage(
        string fullName,
        string email,
        string? phoneNumber,
        string subject,
        string message,
        string? ticketCode = null,
        Guid? userId = null)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainException("CONTACT_NAME_REQUIRED", "Vui lòng nhập họ tên.");
        if (string.IsNullOrWhiteSpace(email))
            throw new DomainException("CONTACT_EMAIL_REQUIRED", "Vui lòng nhập địa chỉ email.");
        if (string.IsNullOrWhiteSpace(subject))
            throw new DomainException("CONTACT_SUBJECT_REQUIRED", "Vui lòng nhập tiêu đề.");
        if (string.IsNullOrWhiteSpace(message))
            throw new DomainException("CONTACT_MESSAGE_REQUIRED", "Vui lòng nhập nội dung liên hệ.");

        FullName = fullName.Trim();
        Email = email.Trim().ToLowerInvariant();
        PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
        Subject = subject.Trim();
        Message = message.Trim();
        Status = "New";
        TicketCode = string.IsNullOrWhiteSpace(ticketCode) ? null : ticketCode.Trim().ToUpperInvariant();
        UserId = userId;
    }

    public void Reply(string reply, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(reply))
            throw new DomainException("CONTACT_REPLY_REQUIRED", "Nội dung phản hồi không được để trống.");

        AdminReply = reply.Trim();
        Status = "Resolved";
        RepliedAt = utcNow;
        Touch(utcNow);
    }
}
