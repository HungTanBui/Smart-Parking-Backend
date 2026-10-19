using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;

namespace SmartParking.Vehicle.Infrastructure.Persistence.Repositories;

public class VehicleCertificateRepository : IVehicleCertificateRepository
{
    private readonly VehicleDbContext _context;

    public VehicleCertificateRepository(VehicleDbContext context)
    {
        _context = context;
    }

    public async Task<VehicleRegistrationCertificate?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.Certificates.FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<IReadOnlyList<VehicleRegistrationCertificate>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.Certificates
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UploadedAt)
            .ToListAsync(ct);
    }

    public async Task AddAsync(VehicleRegistrationCertificate certificate, CancellationToken ct = default)
    {
        await _context.Certificates.AddAsync(certificate, ct);
    }

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        return await _context.SaveChangesAsync(ct);
    }
}
