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

    /// <summary>Stores up to three encrypted images for an active session.</summary>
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
        foreach (var original in request.Files)
        {
            byte[] clean;
            string contentType;
            try { clean = LostTicketImageSanitizer.Sanitize(original, out contentType); }
            catch (ArgumentException) { throw new BadRequestException(SessionMessages.LostTicketDocumentUploadInvalid); }
            if (clean.Length == 0) throw new BadRequestException(SessionMessages.LostTicketDocumentUploadInvalid);
            var id = Guid.NewGuid();
            var path = await storage.UploadAsync(request.SessionId, id, protector.Encrypt(clean), cancellationToken);
            var document = LostTicketDocument.Create(id, request.SessionId, path, contentType, clean.LongLength,
                Convert.ToHexString(SHA256.HashData(clean)), protector.ActiveKeyId, request.UserId, now, now.AddDays(Math.Max(1, request.RetentionDays)));
            await documents.AddAsync(document, cancellationToken);
            ids.Add(id);
            logger.LogInformation("Lost ticket document uploaded. UserId={UserId} Role={Role} SessionId={SessionId} DocumentId={DocumentId}", request.UserId, request.Role, request.SessionId, id);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ids;
    }
}
