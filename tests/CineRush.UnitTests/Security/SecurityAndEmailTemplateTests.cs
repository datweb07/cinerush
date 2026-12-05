using CineRush.Application.Common.Security;

namespace CineRush.UnitTests.Security;

public sealed class SecurityHelpersTests
{
    [Fact]
    public void PiiMasker_MasksEmailAndPhone()
    {
        Assert.Equal("d***@cinerush.vn", PiiMasker.MaskEmail("dat@cinerush.vn"));
        Assert.Equal("***@x.com", PiiMasker.MaskEmail("a@x.com"));
        Assert.Equal("09***89", PiiMasker.MaskPhone("0901234589"));
        Assert.Equal("***", PiiMasker.MaskPhone("123"));
    }

    [Fact]
    public void ImageUploadValidator_ValidatesMagicBytes()
    {
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0 };
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
        var webp = new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 };
        var exe = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0, 0, 0, 0, 0, 0, 0, 0 };

        Assert.True(ImageUploadValidator.HasValidImageMagicBytes(jpeg));
        Assert.True(ImageUploadValidator.HasValidImageMagicBytes(png));
        Assert.True(ImageUploadValidator.HasValidImageMagicBytes(webp));
        Assert.False(ImageUploadValidator.HasValidImageMagicBytes(exe));
    }
}
