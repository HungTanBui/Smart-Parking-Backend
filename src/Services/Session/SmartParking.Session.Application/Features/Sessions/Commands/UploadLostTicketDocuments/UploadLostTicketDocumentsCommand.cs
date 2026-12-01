using MediatR;

namespace SmartParking.Session.Application.Features.Sessions.Commands.UploadLostTicketDocuments;

/// <summary>Uploads identity document images for a lost walk-in ticket.</summary>
/// <param name="SessionId">Active session receiving the document.</param><param name="Files">Image bytes supplied by the operator.</param><param name="UserId">Uploader identity.</param><param name="Role">Uploader role.</param><param name="RetentionDays">Configured retention period.</param>
public sealed record UploadLostTicketDocumentsCommand(Guid SessionId, IReadOnlyList<byte[]> Files, Guid UserId, string Role, int RetentionDays) : IRequest<IReadOnlyList<Guid>>;
