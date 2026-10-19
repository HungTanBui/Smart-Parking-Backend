namespace SmartParking.Vehicle.Application.Common.Images;

public enum ImageFormat
{
    Unknown = 0,
    Jpeg,
    Png
}

/// <summary>
/// Detects the real image type from the file content (magic bytes),
/// independent of the file name or the Content-Type sent by the client.
/// </summary>
public static class ImageFormatDetector
{
    private static readonly byte[] JpegSignature = { 0xFF, 0xD8, 0xFF };
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static ImageFormat Detect(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(JpegSignature))
            return ImageFormat.Jpeg;

        if (content.StartsWith(PngSignature))
            return ImageFormat.Png;

        return ImageFormat.Unknown;
    }

    public static string ToContentType(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => "image/jpeg",
        ImageFormat.Png => "image/png",
        _ => "application/octet-stream"
    };

    public static string ToExtension(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => "jpg",
        ImageFormat.Png => "png",
        _ => "bin"
    };
}
