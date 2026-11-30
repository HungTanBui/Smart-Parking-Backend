using MediatR;

namespace SmartParking.Session.Application.Features.Sessions.Queries.ListLostTicketDocuments;

/// <summary>Lists the identity document photos of a session without returning any image bytes.</summary>
/// <param name="SessionId">Owning session.</param><param name="UserId">Viewer identity.</param><param name="Role">Viewer role, written to the audit line.</param>
public sealed record ListLostTicketDocumentsQuery(Guid SessionId, Guid UserId, string Role) : IRequest<IReadOnlyList<LostTicketDocumentListItemDto>>;

/// <summary>Metadata of one lost-ticket document photo.</summary>
/// <param name="Id">Document identifier.</param>
/// <param name="ContentType">Image media type.</param>
/// <param name="SizeBytes">Plain image size in bytes.</param>
/// <param name="UploadedByUserId">Identifier of the user who uploaded the photo.</param>
/// <param name="UploadedAtUtc">Upload timestamp in UTC.</param>
/// <param name="ExpiresAtUtc">UTC expiration timestamp.</param>
/// <param name="IsAvailable">True when the photo is neither deleted nor expired.</param>
public sealed record LostTicketDocumentListItemDto(
    Guid Id,
    string ContentType,
    long SizeBytes,
    Guid UploadedByUserId,
    DateTime UploadedAtUtc,
    DateTime ExpiresAtUtc,
    bool IsAvailable);
