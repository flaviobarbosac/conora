using SkiaSharp;

namespace Conora.Services;

/// <summary>Shrinks a receipt photo before OCR. The stored file stays as received.</summary>
internal static class ReceiptImageShrink
{
    public const int MaxEdge = 1600;

    public static (byte[] Bytes, string MimeType) ForReading(byte[] bytes, string mimeType)
    {
        if (mimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase))
            return (bytes, mimeType);

        try
        {
            using var bitmap = SKBitmap.Decode(bytes);
            if (bitmap is null)
                return (bytes, mimeType);

            var edge = Math.Max(bitmap.Width, bitmap.Height);
            if (edge <= MaxEdge)
                return (bytes, mimeType);

            var scale = MaxEdge / (double)edge;
            var width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
            var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
            using var resized = bitmap.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear));
            if (resized is null)
                return (bytes, mimeType);

            using var image = SKImage.FromBitmap(resized);
            using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 80);
            return encoded is null ? (bytes, mimeType) : (encoded.ToArray(), "image/jpeg");
        }
        catch (ArgumentException)
        {
            return (bytes, mimeType);
        }
    }
}
