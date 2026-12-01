namespace SmartParking.Session.Application.Common.Images;

/// <summary>Detects supported image formats from bytes and removes JPEG metadata segments.</summary>
public static class LostTicketImageSanitizer
{
    /// <summary>Validates the magic bytes and strips JPEG APP1 segments.</summary>
    /// <param name="bytes">Uploaded image bytes.</param>
    /// <param name="contentType">Detected content type.</param>
    /// <returns>Sanitized image bytes.</returns>
    /// <exception cref="ArgumentException">The bytes are not a supported image.</exception>
    public static byte[] Sanitize(byte[] bytes, out string contentType)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff)
        {
            contentType = "image/jpeg";
            return StripJpegApp1(bytes);
        }
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            contentType = "image/png";
            return bytes;
        }
        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            contentType = "image/webp";
            return bytes;
        }
        throw new ArgumentException("Unsupported image bytes.");
    }

    /// <summary>Removes JPEG APP1 segments while preserving all other segments and scan data.</summary>
    /// <param name="bytes">JPEG file bytes.</param>
    /// <returns>JPEG bytes without APP1 metadata segments.</returns>
    private static byte[] StripJpegApp1(byte[] bytes)
    {
        using var output = new MemoryStream(bytes.Length);
        output.Write(bytes, 0, 2);
        var position = 2;
        while (position + 4 <= bytes.Length && bytes[position] == 0xff)
        {
            var markerStart = position;
            while (position < bytes.Length && bytes[position] == 0xff) position++;
            if (position >= bytes.Length) break;
            var marker = bytes[position++];
            if (marker == 0xda) { output.Write(bytes, markerStart, bytes.Length - markerStart); return output.ToArray(); }
            if (marker == 0xd9 || marker == 0x01 || (marker >= 0xd0 && marker <= 0xd7))
            {
                output.Write(bytes, markerStart, position - markerStart);
                continue;
            }
            if (position + 2 > bytes.Length) break;
            var length = (bytes[position] << 8) | bytes[position + 1];
            if (length < 2 || position + length > bytes.Length) break;
            if (marker != 0xe1) output.Write(bytes, markerStart, position + length - markerStart);
            position += length;
        }
        if (position < bytes.Length) output.Write(bytes, position, bytes.Length - position);
        return output.ToArray();
    }
}
