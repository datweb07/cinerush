using CineRush.Application.Common.Interfaces;
using QRCoder;

namespace CineRush.Infrastructure.Services;

/// <summary>
/// Pure managed PNG QR code generator (no System.Drawing / libgdiplus native dependency on Linux containers).
/// </summary>
public sealed class PngQrCodeGenerator : IQrCodeGenerator
{
    public byte[] GeneratePng(string payload, int pixelsPerModule = 10)
    {
        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        var pngQr = new PngByteQRCode(qrData);
        return pngQr.GetGraphic(pixelsPerModule);
    }
}
