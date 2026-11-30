using SkiaSharp;
using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class ReceiptImageShrinkTests
{
    [Fact]
    public void Pdf_is_left_as_received()
    {
        var bytes = "%PDF-1.4"u8.ToArray();

        var prepared = ReceiptImageShrink.ForReading(bytes, "application/pdf");

        Assert.Same(bytes, prepared.Bytes);
        Assert.Equal("application/pdf", prepared.MimeType);
    }

    [Fact]
    public void Unreadable_bytes_are_left_as_received()
    {
        var bytes = "not-an-image"u8.ToArray();

        var prepared = ReceiptImageShrink.ForReading(bytes, "image/jpeg");

        Assert.Same(bytes, prepared.Bytes);
        Assert.Equal("image/jpeg", prepared.MimeType);
    }

    [Fact]
    public void Photo_larger_than_the_reading_edge_is_reduced_to_jpeg()
    {
        var bytes = Encode(3200, 1800, SKEncodedImageFormat.Png);

        var prepared = ReceiptImageShrink.ForReading(bytes, "image/png");

        using var reduced = SKBitmap.Decode(prepared.Bytes);
        Assert.Equal("image/jpeg", prepared.MimeType);
        Assert.Equal(1600, Math.Max(reduced.Width, reduced.Height));
    }

    [Fact]
    public void Photo_already_small_enough_keeps_the_original_bytes()
    {
        var bytes = Encode(800, 600, SKEncodedImageFormat.Jpeg);

        var prepared = ReceiptImageShrink.ForReading(bytes, "image/jpeg");

        Assert.Same(bytes, prepared.Bytes);
        Assert.Equal("image/jpeg", prepared.MimeType);
    }

    private static byte[] Encode(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 80);
        return data.ToArray();
    }
}
