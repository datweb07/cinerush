using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class InvoiceRequest : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Guid UserId { get; private set; }
    public string InvoiceNumber { get; private set; } = string.Empty;
    public string TaxCode { get; private set; } = string.Empty;
    public string CompanyName { get; private set; } = string.Empty;
    public string CompanyAddress { get; private set; } = string.Empty;
    public string RecipientEmail { get; private set; } = string.Empty;
    public decimal TotalAmount { get; private set; }
    public string Status { get; private set; } = "Issued";

    private InvoiceRequest() { }

    public InvoiceRequest(
        Guid bookingId,
        Guid userId,
        string invoiceNumber,
        string taxCode,
        string companyName,
        string companyAddress,
        string recipientEmail,
        decimal totalAmount)
    {
        if (string.IsNullOrWhiteSpace(taxCode) || taxCode.Trim().Length < 10)
            throw new DomainException("INVOICE_TAX_CODE_INVALID", "Mã số thuế không hợp lệ (tối thiểu 10 ký tự).");
        if (string.IsNullOrWhiteSpace(companyName))
            throw new DomainException("INVOICE_COMPANY_REQUIRED", "Tên công ty / đơn vị không được để trống.");
        if (string.IsNullOrWhiteSpace(companyAddress))
            throw new DomainException("INVOICE_ADDRESS_REQUIRED", "Địa chỉ xuất hóa đơn không được để trống.");
        if (string.IsNullOrWhiteSpace(recipientEmail) || !recipientEmail.Contains('@'))
            throw new DomainException("INVOICE_EMAIL_INVALID", "Email nhận hóa đơn không hợp lệ.");

        BookingId = bookingId;
        UserId = userId;
        InvoiceNumber = invoiceNumber.Trim().ToUpperInvariant();
        TaxCode = taxCode.Trim();
        CompanyName = companyName.Trim();
        CompanyAddress = companyAddress.Trim();
        RecipientEmail = recipientEmail.Trim();
        TotalAmount = totalAmount;
        Status = "Issued";
    }
}
