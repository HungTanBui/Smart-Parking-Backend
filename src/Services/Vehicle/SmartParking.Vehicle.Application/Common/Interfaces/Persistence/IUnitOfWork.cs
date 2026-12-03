using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Common.Interfaces.Persistence;

public interface IUnitOfWork
{
    IVehicleRepository VehicleRepository { get; }
    IVehicleCertificateRepository CertificateRepository { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
