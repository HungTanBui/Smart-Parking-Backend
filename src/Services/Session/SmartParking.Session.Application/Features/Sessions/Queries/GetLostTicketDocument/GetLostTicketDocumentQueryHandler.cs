using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetLostTicketDocument;

/// <summary>Loads and decrypts a retained lost-ticket document.</summary>
/// <param name="documents">Document metadata repository.</param><param name="storage">Private encrypted object storage.</param><param name="protector">AES-GCM document protector.</param><param name="logger">Audit logger.</param>
public sealed class GetLostTicketDocumentQueryHandler(ILostTicketDocumentRepository documents, ILostTicketDocumentStorage storage,
    ILostTicketDocumentProtector protector, ILogger<GetLostTicketDocumentQueryHandler> logger) : IRequestHandler<GetLostTicketDocumentQuery, LostTicketDocumentImage>
{
    /// <summary>Returns decrypted bytes for an unexpired document.</summary>
    /// <param name="request">Document query.</param><param name="cancellationToken">Cancellation token.</param><returns>Decrypted image.</returns>
    public async Task<LostTicketDocumentImage> Handle(GetLostTicketDocumentQuery request, CancellationToken cancellationToken)
    {
        var document = await documents.GetViewableAsync(request.SessionId, request.DocumentId, DateTime.UtcNow, cancellationToken);
        if (document == null) throw new NotFoundException(SessionMessages.LostTicketDocumentNotFound);
        var encrypted = await storage.DownloadEncryptedAsync(document.ObjectPath, cancellationToken);
        if (encrypted == null) throw new NotFoundException(SessionMessages.LostTicketDocumentNotFound);
        var plain = protector.Decrypt(encrypted, document.KeyId);
        logger.LogInformation("Lost ticket document viewed. UserId={UserId} Role={Role} SessionId={SessionId} DocumentId={DocumentId}", request.UserId, request.Role, request.SessionId, request.DocumentId);
        return new LostTicketDocumentImage(plain, document.ContentType);
    }
}
