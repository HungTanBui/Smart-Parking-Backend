using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

public class LotPricingRepository : ILotPricingRepository
{
    private readonly ParkingDbContext _context;

    public LotPricingRepository(ParkingDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<LotPricingPolicy>> GetByLotAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.LotPricingPolicies
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId)
            .OrderByDescending(x => x.Version)
            .ToListAsync(cancellationToken);
    }

    public async Task<LotPricingPolicy?> GetEffectiveAsync(Guid lotId, DateTime atUtc, CancellationToken cancellationToken = default)
    {
        return await _context.LotPricingPolicies
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId && x.EffectiveFrom <= atUtc)
            .OrderByDescending(x => x.EffectiveFrom)
            .ThenByDescending(x => x.Version)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<int> GetLatestVersionAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.LotPricingPolicies
            .Where(x => x.ParkingLotId == lotId)
            .Select(x => (int?)x.Version)
            .MaxAsync(cancellationToken) ?? 0;
    }

    public async Task AddAsync(LotPricingPolicy policy, CancellationToken cancellationToken = default)
    {
        await _context.LotPricingPolicies.AddAsync(policy, cancellationToken);
    }
}
