using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.ListLostTicketDocuments;

/// <summary>Reads the photo metadata of a lost-ticket session and writes an audit line.</summary>
/// <param name="documents">Document metadata repository.</param>
/// <param name="sessions">Session repository, used to answer 404 for a missing session.</param>
/// <param name="time">Clock deciding whether a stored photo has expired.</param>
/// <param name="logger">Audit logger.</param>
public sealed class ListLostTicketDocumentsQueryHandler(
    ILostTicketDocumentRepository documents,
    IParkingSessionRepository sessions,
    TimeProvider time,
    ILogger<ListLostTicketDocumentsQueryHandler> logger)
    : IRequestHandler<ListLostTicketDocumentsQuery, IReadOnlyList<LostTicketDocumentListItemDto>>
{
    /// <summary>Lists the session's photos in upload order, flagging deleted and expired ones as unavailable.</summary>
    /// <param name="request">Session and viewer identity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session's photo metadata.</returns>
    /// <exception cref="NotFoundException">The session does not exist (404).</exception>
    public async Task<IReadOnlyList<LostTicketDocumentListItemDto>> Handle(ListLostTicketDocumentsQuery request, CancellationToken cancellationToken)
    {
        if (await sessions.GetByIdAsync(request.SessionId, cancellationToken) == null)
            throw new NotFoundException(SessionMessages.SessionDetailNotFound);

        var nowUtc = time.GetUtcNow().UtcDateTime;
        var rows = await documents.GetBySessionAsync(request.SessionId, cancellationToken);
        var items = rows
            .Select(row => new LostTicketDocumentListItemDto(
                row.Id,
                row.ContentType,
                row.SizeBytes,
                row.UploadedByUserId,
                row.UploadedAtUtc,
                row.ExpiresAtUtc,
                row.DeletedAtUtc == null && row.ExpiresAtUtc > nowUtc))
            .ToList();

        logger.LogInformation("Lost ticket documents listed. UserId={UserId} Role={Role} SessionId={SessionId} Count={Count}",
            request.UserId, request.Role, request.SessionId, items.Count);
        return items;
    }
}
