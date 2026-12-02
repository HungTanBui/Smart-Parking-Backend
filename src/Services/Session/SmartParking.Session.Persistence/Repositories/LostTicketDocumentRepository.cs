using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Persistence.Repositories;

/// <summary>Persists lost-ticket document metadata through the Session database.</summary>
/// <param name="context">Session database context.</param>
public sealed class LostTicketDocumentRepository(SessionDbContext context) : ILostTicketDocumentRepository
{
    /// <inheritdoc />
    public async Task<bool?> IsSessionActiveAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var session = await context.ParkingSessions.AsNoTracking().Where(x => x.Id == sessionId)
            .Select(x => (ParkingSessionStatus?)x.Status).FirstOrDefaultAsync(cancellationToken);
        return session.HasValue ? session == ParkingSessionStatus.Active : null;
    }

    /// <inheritdoc />
    public async Task AddAsync(LostTicketDocument document, CancellationToken cancellationToken = default) =>
        await context.Set<LostTicketDocument>().AddAsync(document, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<Guid>> GetValidIdsAsync(Guid sessionId, IReadOnlyCollection<Guid> documentIds, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        await context.Set<LostTicketDocument>().AsNoTracking()
            .Where(x => x.SessionId == sessionId && x.DeletedAtUtc == null && x.ExpiresAtUtc > nowUtc && documentIds.Contains(x.Id))
            .Select(x => x.Id).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<LostTicketDocument?> GetViewableAsync(Guid sessionId, Guid documentId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        context.Set<LostTicketDocument>().AsNoTracking().FirstOrDefaultAsync(x => x.SessionId == sessionId && x.Id == documentId && x.DeletedAtUtc == null && x.ExpiresAtUtc > nowUtc, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<LostTicketDocument>> GetExpiredAsync(DateTime nowUtc, CancellationToken cancellationToken = default) =>
        await context.Set<LostTicketDocument>().Where(x => x.DeletedAtUtc == null && x.ExpiresAtUtc <= nowUtc).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<LostTicketDocument>> GetBySessionAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        await context.Set<LostTicketDocument>().AsNoTracking()
            .Where(x => x.SessionId == sessionId)
            .OrderBy(x => x.UploadedAtUtc)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task MarkDeletedAsync(LostTicketDocument document, DateTime deletedAtUtc, CancellationToken cancellationToken = default)
    {
        document.MarkDeleted(deletedAtUtc);
        await context.SaveChangesAsync(cancellationToken);
    }
}
