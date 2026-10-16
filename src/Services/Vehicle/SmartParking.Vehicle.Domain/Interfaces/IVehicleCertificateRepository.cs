using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Domain.Interfaces;

public interface IVehicleCertificateRepository
{
    Task<VehicleRegistrationCertificate?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<VehicleRegistrationCertificate>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task AddAsync(VehicleRegistrationCertificate certificate, CancellationToken ct = default);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
