using Conora.Services;
using SkiaSharp;
using Xunit;

namespace Conora.UnitTests;

public class ReceiptImagePrepTests
{
    [Fact]
    public void Pdf_goes_as_received()
    {
        var bytes = "%PDF-1.7 fake"u8.ToArray();

        var parts = ReceiptImagePrep.ForReading(bytes, ReceiptFileKind.Pdf);

        Assert.Single(parts);
        Assert.Same(bytes, parts[0].Bytes);
        Assert.Equal("application/pdf", parts[0].MimeType);
    }

    [Fact]
    public void Photo_that_cannot_be_decoded_goes_as_received_with_its_real_type()
    {
        byte[] bytes = [0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'c', 0, 0];

        var parts = ReceiptImagePrep.ForReading(bytes, ReceiptFileKind.Heic);

        Assert.Single(parts);
        Assert.Same(bytes, parts[0].Bytes);
        Assert.Equal("image/heic", parts[0].MimeType);
    }

    [Fact]
    public void Small_upright_photo_is_not_touched()
    {
        var bytes = Jpeg(1200, 900);

        var parts = ReceiptImagePrep.ForReading(bytes, ReceiptFileKind.Jpeg);

        Assert.Single(parts);
        Assert.Same(bytes, parts[0].Bytes);
    }

    [Fact]
    public void Large_photo_is_reduced_to_the_reading_limit_and_keeps_its_shape()
    {
        var parts = ReceiptImagePrep.ForReading(Jpeg(6000, 4500), ReceiptFileKind.Jpeg);

        Assert.Single(parts);
        using var read = SKBitmap.Decode(parts[0].Bytes);
        Assert.Equal(ReceiptImagePrep.MaxEdge, read.Width);
        Assert.Equal(2304, read.Height);
        Assert.Equal("image/jpeg", parts[0].MimeType);
    }

    [Fact]
    public void Long_receipt_is_cut_into_overlapping_pieces_that_keep_the_width()
    {
        var parts = ReceiptImagePrep.ForReading(Jpeg(1200, 6000), ReceiptFileKind.Jpeg);

        Assert.Equal(4, parts.Count);
        var heights = 0;
        foreach (var part in parts)
        {
            using var piece = SKBitmap.Decode(part.Bytes);
            Assert.True(piece.Width >= ReceiptImagePrep.MinShortEdge);
            heights += piece.Height;
        }

        // The pieces add up to more than the page because neighbours repeat a strip.
        Assert.True(heights > 6000 * 1100 / 1200);
    }

    [Fact]
    public void Slices_cover_the_whole_page_in_reading_order()
    {
        var areas = ReceiptImagePrep.Slices(1000, 5000, 5.0);

        Assert.Equal(0, areas[0].Top);
        Assert.Equal(5000, areas[^1].Bottom);
        for (var i = 1; i < areas.Count; i++)
        {
            Assert.True(areas[i].Top < areas[i - 1].Bottom, "neighbours must overlap");
            Assert.True(areas[i].Top > areas[i - 1].Top);
        }
    }

    [Fact]
    public void Sideways_long_receipt_is_cut_along_its_length()
    {
        var areas = ReceiptImagePrep.Slices(5000, 1000, 5.0);

        Assert.Equal(0, areas[0].Left);
        Assert.Equal(5000, areas[^1].Right);
        Assert.All(areas, a => Assert.Equal(1000, a.Height));
    }

    [Fact]
    public void Camera_orientation_tag_is_applied()
    {
        // 200x100 pixels stored sideways; the tag says "turn 90 degrees clockwise to show".
        var bytes = WithOrientation(Jpeg(200, 100, leftHalf: SKColors.Black), 6);

        var parts = ReceiptImagePrep.ForReading(bytes, ReceiptFileKind.Jpeg);

        Assert.Single(parts);
        using var upright = SKBitmap.Decode(parts[0].Bytes);
        Assert.Equal(100, upright.Width);
        Assert.Equal(200, upright.Height);
        // The dark left half of the stored pixels ends up on top.
        Assert.True(upright.GetPixel(50, 30).Red < 80);
        Assert.True(upright.GetPixel(50, 170).Red > 180);
    }

    private static byte[] Jpeg(int width, int height, SKColor? leftHalf = null)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            if (leftHalf is SKColor color)
            {
                using var paint = new SKPaint { Color = color };
                canvas.DrawRect(0, 0, width / 2f, height, paint);
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    /// <summary>Adds an EXIF block with only the orientation tag right after the JPEG start marker.</summary>
    private static byte[] WithOrientation(byte[] jpeg, byte orientation)
    {
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22,
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
            0x00, 0x01,
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, orientation, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00
        ];
        return [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }
}
