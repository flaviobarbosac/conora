namespace Conora.Services;

/// <summary>What a receipt file really is, read from its first bytes. The declared content type is not trusted.</summary>
public enum ReceiptFileKind
{
    Unknown,
    Jpeg,
    Png,
    WebP,
    Heic,
    Pdf,

    /// <summary>GIF or BMP: readable after being re-encoded.</summary>
    OtherImage
}

public static class ReceiptFile
{
    /// <summary>Pass-through files (PDF, HEIC) go to the reader as they are, inside a 20 MB request.</summary>
    public const int MaxPassThroughBytes = 14 * 1024 * 1024;

    public const int MaxImageBytes = 25 * 1024 * 1024;

    private static readonly string[] HeifBrands = ["heic", "heix", "hevc", "hevx", "heim", "heis", "mif1", "msf1"];

    public static ReceiptFileKind Sniff(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 12)
            return ReceiptFileKind.Unknown;

        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ReceiptFileKind.Jpeg;
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return ReceiptFileKind.Png;
        if (Ascii(bytes, 0, "RIFF") && Ascii(bytes, 8, "WEBP"))
            return ReceiptFileKind.WebP;
        if (Ascii(bytes, 0, "GIF8") || Ascii(bytes, 0, "BM"))
            return ReceiptFileKind.OtherImage;

        if (Ascii(bytes, 4, "ftyp"))
        {
            foreach (var brand in HeifBrands)
            {
                if (Ascii(bytes, 8, brand))
                    return ReceiptFileKind.Heic;
            }

            return ReceiptFileKind.Unknown;
        }

        // Some scanners write a few bytes before the PDF header.
        var head = bytes[..Math.Min(bytes.Length, 1024)];
        return head.IndexOf("%PDF-"u8) >= 0 ? ReceiptFileKind.Pdf : ReceiptFileKind.Unknown;
    }

    public static string MimeType(ReceiptFileKind kind) => kind switch
    {
        ReceiptFileKind.Png => "image/png",
        ReceiptFileKind.WebP => "image/webp",
        ReceiptFileKind.Heic => "image/heic",
        ReceiptFileKind.Pdf => "application/pdf",
        _ => "image/jpeg"
    };

    private static bool Ascii(ReadOnlySpan<byte> bytes, int offset, string text)
    {
        if (bytes.Length < offset + text.Length)
            return false;
        for (var i = 0; i < text.Length; i++)
        {
            if (bytes[offset + i] != text[i])
                return false;
        }

        return true;
    }
}
