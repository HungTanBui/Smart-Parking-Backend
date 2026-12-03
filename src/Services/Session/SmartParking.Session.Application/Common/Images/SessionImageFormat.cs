using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;

namespace SmartParking.Session.Application.Common.Images;

/// <summary>
/// Detects the real image type from its magic bytes. Copied from the Vehicle service on purpose:
/// services must not reference each other, and the client-sent Content-Type cannot be trusted.
/// </summary>
public static class SessionImageFormat
{
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";

    private static readonly byte[] JpegSignature = { 0xFF, 0xD8, 0xFF };
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>
    /// Detects the image type from the content.
    /// </summary>
    /// <param name="content">The image bytes.</param>
    /// <returns>"image/jpeg", "image/png", or null when the bytes are neither.</returns>
    public static string? Detect(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(JpegSignature))
        {
            return Jpeg;
        }

        return content.StartsWith(PngSignature) ? Png : null;
    }

    /// <summary>
    /// Returns the content type to store for an uploaded image, taken from its bytes and never from the client.
    /// </summary>
    /// <param name="content">The image bytes.</param>
    /// <returns>"image/jpeg" or "image/png".</returns>
    /// <exception cref="BadRequestException">The bytes are not a JPEG or PNG image (400, INVALID_IMAGE_FORMAT).</exception>
    public static string RequireSupported(ReadOnlySpan<byte> content) =>
        Detect(content) ?? throw new BadRequestException(SessionMessages.InvalidImageFormat, ErrorCodes.InvalidImageFormat);

    /// <summary>
    /// Decodes a data URL or raw base64 string into bytes.
    /// </summary>
    /// <param name="dataUrlOrBase64">A "data:&lt;mime&gt;;base64,..." URL or plain base64.</param>
    /// <param name="contentType">The MIME type named in the data URL, or "image/jpeg". Not trusted for storage.</param>
    /// <returns>The bytes, or null when the input is empty or not valid base64.</returns>
    public static byte[]? TryDecodeDataUrl(string? dataUrlOrBase64, out string contentType)
    {
        contentType = Jpeg;
        if (string.IsNullOrWhiteSpace(dataUrlOrBase64))
        {
            return null;
        }

        var raw = dataUrlOrBase64.Trim();
        if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var commaIdx = raw.IndexOf(',');
            if (commaIdx < 0)
            {
                return null;
            }

            var header = raw[5..commaIdx];
            var semiIdx = header.IndexOf(';');
            if (semiIdx > 0)
            {
                contentType = header[..semiIdx];
            }

            raw = raw[(commaIdx + 1)..];
        }

        try
        {
            return Convert.FromBase64String(raw);
        }
        catch
        {
            return null;
        }
    }
}
