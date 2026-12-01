namespace SmartParking.Session.Domain.Entities;

/// <summary>Stores metadata for an encrypted identity document image attached to a lost-ticket report.</summary>
public class LostTicketDocument
{
    /// <summary>Gets the document identifier.</summary>
    public Guid Id { get; private set; }
    /// <summary>Gets the owning parking session identifier.</summary>
    public Guid SessionId { get; private set; }
    /// <summary>Gets the private object storage path.</summary>
    public string ObjectPath { get; private set; } = string.Empty;
    /// <summary>Gets the detected image media type.</summary>
    public string ContentType { get; private set; } = string.Empty;
    /// <summary>Gets the plain image byte count.</summary>
    public long SizeBytes { get; private set; }
    /// <summary>Gets the SHA-256 digest of the plain image bytes in hexadecimal.</summary>
    public string Sha256 { get; private set; } = string.Empty;
    /// <summary>Gets the encryption key identifier.</summary>
    public string KeyId { get; private set; } = string.Empty;
    /// <summary>Gets the uploading user identifier.</summary>
    public Guid UploadedByUserId { get; private set; }
    /// <summary>Gets the upload timestamp in UTC.</summary>
    public DateTime UploadedAtUtc { get; private set; }
    /// <summary>Gets the UTC expiration timestamp.</summary>
    public DateTime ExpiresAtUtc { get; private set; }
    /// <summary>Gets the UTC deletion timestamp, if retention has removed this document.</summary>
    public DateTime? DeletedAtUtc { get; private set; }

    private LostTicketDocument() { }

    /// <summary>Creates a document record for an uploaded encrypted image.</summary>
    /// <param name="id">Document identifier.</param><param name="sessionId">Owning session identifier.</param><param name="objectPath">Private storage path.</param><param name="contentType">Detected image content type.</param><param name="sizeBytes">Plain image size in bytes.</param><param name="sha256">SHA-256 digest.</param><param name="keyId">Encryption key identifier.</param><param name="uploadedByUserId">Uploader user identifier.</param><param name="uploadedAtUtc">Upload timestamp.</param><param name="expiresAtUtc">Expiration timestamp.</param><returns>A new document entity.</returns>
    public static LostTicketDocument Create(Guid id, Guid sessionId, string objectPath, string contentType, long sizeBytes, string sha256, string keyId, Guid uploadedByUserId, DateTime uploadedAtUtc, DateTime expiresAtUtc) => new()
    {
        Id = id, SessionId = sessionId, ObjectPath = objectPath, ContentType = contentType, SizeBytes = sizeBytes,
        Sha256 = sha256, KeyId = keyId, UploadedByUserId = uploadedByUserId, UploadedAtUtc = uploadedAtUtc,
        ExpiresAtUtc = expiresAtUtc
    };

    /// <summary>Marks a document deleted after its encrypted object has been removed.</summary>
    /// <param name="deletedAtUtc">Deletion timestamp in UTC.</param>
    public void MarkDeleted(DateTime deletedAtUtc) => DeletedAtUtc = deletedAtUtc;
}
