using MediatR;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetLostTicketDocument;

/// <summary>Retrieves a decrypted lost-ticket document image.</summary>
/// <param name="SessionId">Owning session.</param><param name="DocumentId">Document identifier.</param><param name="UserId">Viewer identity.</param><param name="Role">Viewer role.</param>
public sealed record GetLostTicketDocumentQuery(Guid SessionId, Guid DocumentId, Guid UserId, string Role) : IRequest<LostTicketDocumentImage>;

/// <summary>Decrypted document bytes and detected content type.</summary>
/// <param name="Bytes">Image bytes.</param><param name="ContentType">Image media type.</param>
public sealed record LostTicketDocumentImage(byte[] Bytes, string ContentType);
