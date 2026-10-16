using SmartParking.Vehicle.Application.Common.Interfaces.Persistence;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Infrastructure.Persistence.Repositories;

namespace SmartParking.Vehicle.Persistence.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly VehicleDbContext _context;
    private IVehicleRepository? _vehicleRepository;
    private IVehicleCertificateRepository? _certificateRepository;

    public UnitOfWork(VehicleDbContext context, IVehicleRepository vehicleRepository, IVehicleCertificateRepository certificateRepository)
    {
        _context = context;
        _vehicleRepository = vehicleRepository;
        _certificateRepository = certificateRepository;
    }

    public IVehicleRepository VehicleRepository => _vehicleRepository ??= new VehicleRepository(_context);
    public IVehicleCertificateRepository CertificateRepository => _certificateRepository ??= new VehicleCertificateRepository(_context);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}
