using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class ReceiptFileTests
{
    [Fact]
    public void Kind_comes_from_the_bytes()
    {
        Assert.Equal(ReceiptFileKind.Jpeg, ReceiptFile.Sniff([0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Equal(ReceiptFileKind.Png, ReceiptFile.Sniff([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]));
        Assert.Equal(ReceiptFileKind.WebP, ReceiptFile.Sniff("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Equal(ReceiptFileKind.Pdf, ReceiptFile.Sniff("%PDF-1.7\n1 0 obj"u8));
        Assert.Equal(ReceiptFileKind.OtherImage, ReceiptFile.Sniff("GIF89a\0\0\0\0\0\0"u8));
    }

    [Theory]
    [InlineData("heic")]
    [InlineData("heix")]
    [InlineData("mif1")]
    public void Iphone_photo_is_heic_even_when_it_was_labelled_jpeg(string brand)
    {
        byte[] bytes = [0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p',
            (byte)brand[0], (byte)brand[1], (byte)brand[2], (byte)brand[3], 0, 0, 0, 0];

        Assert.Equal(ReceiptFileKind.Heic, ReceiptFile.Sniff(bytes));
        Assert.Equal("image/heic", ReceiptFile.MimeType(ReceiptFileKind.Heic));
    }

    [Fact]
    public void Text_video_and_tiny_files_are_not_receipts()
    {
        Assert.Equal(ReceiptFileKind.Unknown, ReceiptFile.Sniff("just some text here"u8));
        Assert.Equal(ReceiptFileKind.Unknown, ReceiptFile.Sniff("\0\0\0\u0018ftypmp42\0\0\0\0"u8));
        Assert.Equal(ReceiptFileKind.Unknown, ReceiptFile.Sniff([0xFF, 0xD8]));
    }
}
