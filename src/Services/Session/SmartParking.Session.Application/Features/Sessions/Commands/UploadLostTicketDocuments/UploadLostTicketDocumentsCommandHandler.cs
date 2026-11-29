using System.Security.Cryptography;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Images;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Commands.UploadLostTicketDocuments;

/// <summary>Validates, sanitizes, encrypts and stores lost-ticket identity images.</summary>
/// <param name="documents">Document metadata repository.</param><param name="storage">Private encrypted object storage.</param><param name="protector">AES-GCM document protector.</param><param name="unitOfWork">Session database unit of work.</param><param name="logger">Audit logger.</param>
public sealed class UploadLostTicketDocumentsCommandHandler(
    ILostTicketDocumentRepository documents, ILostTicketDocumentStorage storage, ILostTicketDocumentProtector protector,
    IUnitOfWork unitOfWork, ILogger<UploadLostTicketDocumentsCommandHandler> logger) : IRequestHandler<UploadLostTicketDocumentsCommand, IReadOnlyList<Guid>>
{
    private const int MaxFileBytes = 5 * 1024 * 1024;

    /// <summary>Stores up to three encrypted images for an active session, removing partial uploads on failure.</summary>
    /// <param name="request">Upload command.</param><param name="cancellationToken">Cancellation token.</param><returns>Created document identifiers.</returns>
    public async Task<IReadOnlyList<Guid>> Handle(UploadLostTicketDocumentsCommand request, CancellationToken cancellationToken)
    {
        if (request.Files.Count is < 1 or > 3 || request.Files.Any(x => x.Length == 0 || x.Length > MaxFileBytes))
            throw new BadRequestException(SessionMessages.LostTicketDocumentUploadInvalid);
        var active = await documents.IsSessionActiveAsync(request.SessionId, cancellationToken);
        if (!active.HasValue) throw new NotFoundException(SessionMessages.SessionNotFound);
        if (!active.Value) throw new BadRequestException(SessionMessages.LostTicketSessionInactive);

        var now = DateTime.UtcNow;
        var ids = new List<Guid>(request.Files.Count);
        var uploadedPaths = new List<string>(request.Files.Count);
        try
        {
            foreach (var original in request.Files)
            {
                byte[] clean;
                string contentType;
                try { clean = LostTicketImageSanitizer.Sanitize(original, out contentType); }
                catch (ArgumentException) { throw new BadRequestException(SessionMessages.LostTicketDocumentUploadInvalid); }
                if (clean.Length == 0) throw new BadRequestException(SessionMessages.LostTicketDocumentUploadInvalid);
                var id = Guid.NewGuid();
                var path = await storage.UploadAsync(request.SessionId, id, protector.Encrypt(clean), cancellationToken);
                uploadedPaths.Add(path);
                var document = LostTicketDocument.Create(id, request.SessionId, path, contentType, clean.LongLength,
                    Convert.ToHexString(SHA256.HashData(clean)), protector.ActiveKeyId, request.UserId, now, now.AddDays(Math.Max(1, request.RetentionDays)));
                await documents.AddAsync(document, cancellationToken);
                ids.Add(id);
                logger.LogInformation("Lost ticket document uploaded. UserId={UserId} Role={Role} SessionId={SessionId} DocumentId={DocumentId}", request.UserId, request.Role, request.SessionId, id);
            }
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Best effort even when the caller gave up, so a cancelled request leaves no orphan objects.
            await RemoveUploadedObjectsAsync(request.SessionId, uploadedPaths, CancellationToken.None);
            throw;
        }
        return ids;
    }

    /// <summary>Best-effort removal of objects uploaded by a request that failed, so no orphan rows survive.</summary>
    /// <param name="sessionId">Owning session, used only for logging.</param>
    /// <param name="objectPaths">Paths already stored for this request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Asynchronous cleanup operation.</returns>
    private async Task RemoveUploadedObjectsAsync(Guid sessionId, IReadOnlyList<string> objectPaths, CancellationToken cancellationToken)
    {
        foreach (var objectPath in objectPaths)
        {
            try
            {
                await storage.DeleteAsync(objectPath, cancellationToken);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Could not remove lost-ticket document uploaded for a failed request. ObjectPath={ObjectPath}", objectPath);
            }
        }

        if (objectPaths.Count > 0)
        {
            logger.LogWarning("Removed {Count} lost-ticket document objects after a failed upload. SessionId={SessionId}", objectPaths.Count, sessionId);
        }
    }
}
