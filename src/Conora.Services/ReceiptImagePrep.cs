using SkiaSharp;

namespace Conora.Services;

/// <summary>
/// Gets a receipt photo ready to be read: turns it upright, keeps enough pixels for small print and
/// cuts long receipts into overlapping pieces. The stored file stays as received.
/// </summary>
internal static class ReceiptImagePrep
{
    /// <summary>Longest edge sent in one piece. Above it the photo is reduced.</summary>
    public const int MaxEdge = 3072;

    /// <summary>A long receipt is never reduced below this width, so the print stays legible.</summary>
    public const int MinShortEdge = 1100;

    /// <summary>Long edge over short edge from which the receipt is cut into pieces.</summary>
    public const double SliceFromRatio = 2.2;

    public const int MaxSlices = 4;
    private const double SliceOverlap = 0.12;
    private const int JpegQuality = 88;

    public static IReadOnlyList<(byte[] Bytes, string MimeType)> ForReading(byte[] bytes, ReceiptFileKind kind)
    {
        var asReceived = new[] { (bytes, ReceiptFile.MimeType(kind)) };
        if (kind is ReceiptFileKind.Pdf or ReceiptFileKind.Unknown)
            return asReceived;

        try
        {
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is null)
                return asReceived;

            using var decoded = SKBitmap.Decode(codec);
            if (decoded is null)
                return asReceived;

            var origin = codec.EncodedOrigin;
            using var upright = Upright(decoded, origin);
            var source = upright ?? decoded;

            var longEdge = Math.Max(source.Width, source.Height);
            var shortEdge = Math.Min(source.Width, source.Height);
            var ratio = longEdge / (double)Math.Max(1, shortEdge);
            var sliced = ratio >= SliceFromRatio;

            // A long receipt keeps its width; the pieces bring the length back under the limit.
            var scale = sliced
                ? Math.Min(1d, Math.Max(MaxEdge / (double)longEdge, MinShortEdge / (double)shortEdge))
                : Math.Min(1d, MaxEdge / (double)longEdge);

            var untouched = upright is null && scale >= 1d && !sliced
                            && kind is ReceiptFileKind.Jpeg or ReceiptFileKind.Png or ReceiptFileKind.WebP;
            if (untouched)
                return asReceived;

            using var resized = scale < 1d ? Resize(source, scale) : null;
            var page = resized ?? source;

            if (!sliced)
                return [(Encode(page), "image/jpeg")];

            var pieces = new List<(byte[] Bytes, string MimeType)>();
            foreach (var area in Slices(page.Width, page.Height, ratio))
            {
                using var piece = new SKBitmap();
                if (!page.ExtractSubset(piece, area))
                    return [(Encode(page), "image/jpeg")];
                pieces.Add((Encode(piece), "image/jpeg"));
            }

            return pieces;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return asReceived;
        }
    }

    /// <summary>Cuts along the long edge, in reading order, with a strip repeated between neighbours.</summary>
    internal static IReadOnlyList<SKRectI> Slices(int width, int height, double ratio)
    {
        var count = Math.Clamp((int)Math.Ceiling(ratio / 1.4), 2, MaxSlices);
        var vertical = height >= width;
        var length = vertical ? height : width;
        var size = (int)Math.Ceiling(length / (count - (count - 1) * SliceOverlap));
        var step = (length - size) / (double)(count - 1);

        var areas = new List<SKRectI>(count);
        for (var i = 0; i < count; i++)
        {
            var start = (int)Math.Round(i * step);
            var end = Math.Min(length, start + size);
            areas.Add(vertical
                ? new SKRectI(0, start, width, end)
                : new SKRectI(start, 0, end, height));
        }

        return areas;
    }

    private static SKBitmap? Resize(SKBitmap source, double scale)
    {
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        return source.Resize(
            new SKImageInfo(width, height),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    private static byte[] Encode(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, JpegQuality)
                            ?? throw new InvalidOperationException("JPEG encode failed.");
        return encoded.ToArray();
    }

    /// <summary>Applies the camera orientation tag. Null when the pixels are already upright.</summary>
    private static SKBitmap? Upright(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or 0)
            return null;

        var turned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var width = turned ? source.Height : source.Width;
        var height = turned ? source.Width : source.Height;

        // Maps a source pixel (x, y) to its upright place: scaleX, skewX, transX, skewY, scaleY, transY.
        var matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
            _ => SKMatrix.Identity
        };

        var result = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        canvas.SetMatrix(matrix);
        canvas.DrawBitmap(source, 0, 0);
        canvas.Flush();
        return result;
    }
}
