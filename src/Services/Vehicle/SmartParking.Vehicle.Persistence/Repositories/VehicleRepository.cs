using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;

namespace SmartParking.Vehicle.Infrastructure.Persistence.Repositories;

public class VehicleRepository : IVehicleRepository
{
    private readonly VehicleDbContext _context;

    public VehicleRepository(VehicleDbContext context)
    {
        _context = context;
    }

    public async Task<Domain.Entities.Vehicle?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.Vehicles
            .Include(v => v.Certificates)
            .FirstOrDefaultAsync(v => v.Id == id, ct);
    }

    public async Task<Domain.Entities.Vehicle?> GetByCodeAsync(string vehicleCode, CancellationToken ct = default)
    {
        var trimmed = vehicleCode.Trim();
        return await _context.Vehicles
            .Include(v => v.Certificates)
            .FirstOrDefaultAsync(v => v.VehicleCode == trimmed, ct);
    }

    public async Task<Domain.Entities.Vehicle?> GetByIdOrCodeAsync(string idOrCode, CancellationToken ct = default)
    {
        var trimmed = idOrCode.Trim();
        if (Guid.TryParse(trimmed, out var guid))
        {
            var byId = await GetByIdAsync(guid, ct);
            if (byId != null) return byId;
        }

        return await GetByCodeAsync(trimmed, ct);
    }

    public async Task<Domain.Entities.Vehicle?> GetByNormalizedLicensePlateAsync(string normalizedPlate, CancellationToken ct = default)
    {
        var clean = normalizedPlate.Trim().ToUpperInvariant();
        return await _context.Vehicles
            .Include(v => v.Certificates)
            .FirstOrDefaultAsync(v => v.NormalizedLicensePlate == clean && v.IsActive, ct);
    }

    public async Task<IReadOnlyList<Domain.Entities.Vehicle>> GetActiveVehiclesByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.Vehicles
            .Where(v => v.UserId == userId && v.IsActive)
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<bool> ExistsActiveLicensePlateAsync(string normalizedPlate, Guid? excludeVehicleId = null, CancellationToken ct = default)
    {
        var clean = normalizedPlate.Trim().ToUpperInvariant();
        return await _context.Vehicles.AnyAsync(
            v => v.NormalizedLicensePlate == clean &&
                 v.IsActive &&
                 (!excludeVehicleId.HasValue || v.Id != excludeVehicleId.Value),
            ct);
    }

    public async Task AddAsync(Domain.Entities.Vehicle vehicle, CancellationToken ct = default)
    {
        await _context.Vehicles.AddAsync(vehicle, ct);
    }

    public void Update(Domain.Entities.Vehicle vehicle)
    {
        _context.Vehicles.Update(vehicle);
    }

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        return await _context.SaveChangesAsync(ct);
    }
}
