using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;

namespace SmartParking.Vehicle.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IVehicleShareRepository"/>.
/// </summary>
public class VehicleShareRepository : IVehicleShareRepository
{
    private readonly VehicleDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="VehicleShareRepository"/>.
    /// </summary>
    /// <param name="context">The database context.</param>
    public VehicleShareRepository(VehicleDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc/>
    public async Task<VehicleShare?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.VehicleShares.FirstOrDefaultAsync(s => s.Id == id, ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<VehicleShare>> GetActiveSharesByVehicleIdAsync(Guid vehicleId, CancellationToken ct = default)
    {
        return await _context.VehicleShares
            .Where(s => s.VehicleId == vehicleId && s.Status == VehicleShareStatus.Active)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<VehicleShare>> GetActiveSharesByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.VehicleShares
            .Include(s => s.Vehicle)
            .Where(s => s.SharedWithUserId == userId && s.Status == VehicleShareStatus.Active && s.Vehicle != null && s.Vehicle.IsActive)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<bool> HasActiveShareAsync(Guid vehicleId, Guid userId, CancellationToken ct = default)
    {
        return await _context.VehicleShares
            .AnyAsync(s => s.VehicleId == vehicleId && s.SharedWithUserId == userId && s.Status == VehicleShareStatus.Active, ct);
    }

    /// <inheritdoc/>
    public async Task<VehicleShare?> GetActiveShareByVehicleAndEmailAsync(Guid vehicleId, string recipientEmail, CancellationToken ct = default)
    {
        var normalizedEmail = recipientEmail.Trim().ToLowerInvariant();
        return await _context.VehicleShares
            .FirstOrDefaultAsync(s => s.VehicleId == vehicleId && s.RecipientEmail == normalizedEmail && s.Status == VehicleShareStatus.Active, ct);
    }

    /// <inheritdoc/>
    public async Task<int> CountActiveSharesByVehicleIdAsync(Guid vehicleId, CancellationToken ct = default)
    {
        return await _context.VehicleShares
            .CountAsync(s => s.VehicleId == vehicleId && s.Status == VehicleShareStatus.Active, ct);
    }

    /// <inheritdoc/>
    public async Task AddAsync(VehicleShare share, CancellationToken ct = default)
    {
        await _context.VehicleShares.AddAsync(share, ct);
    }

    /// <inheritdoc/>
    public void Update(VehicleShare share)
    {
        _context.VehicleShares.Update(share);
    }

    /// <inheritdoc/>
    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        return await _context.SaveChangesAsync(ct);
    }
}

