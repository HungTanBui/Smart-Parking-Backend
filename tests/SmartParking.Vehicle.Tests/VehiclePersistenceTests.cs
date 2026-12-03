using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Infrastructure.Persistence.Repositories;
using SmartParking.Vehicle.Persistence.Repositories;
using SmartParking.Vehicle.Persistence.Repositories.BaseRepository;

namespace SmartParking.Vehicle.Tests;

public class VehiclePersistenceTests : IDisposable
{
    private readonly string _dbName;
    private readonly string _connectionString;
    private readonly DbContextOptions<VehicleDbContext> _options;

    public VehiclePersistenceTests()
    {
        _dbName = $"Test_VehicleDb_{Guid.NewGuid():N}";
        _connectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;MultipleActiveResultSets=true";
        _options = new DbContextOptionsBuilder<VehicleDbContext>()
            .UseSqlServer(_connectionString)
            .Options;

        using var context = new VehicleDbContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        try
        {
            using var context = new VehicleDbContext(_options);
            context.Database.EnsureDeleted();
        }
        catch
        {
            // Ignore teardown errors
        }
    }

    [Fact]
    public async Task VehicleRepository_And_UnitOfWork_ShouldPerformAllCrud()
    {
        using var context = new VehicleDbContext(_options);
        var vehicleRepo = new VehicleRepository(context);
        var certRepo = new VehicleCertificateRepository(context);
        var uow = new UnitOfWork(context, vehicleRepo, certRepo);

        // Check property getters of UnitOfWork (both pre-injected and lazy fallback)
        Assert.NotNull(uow.VehicleRepository);
        Assert.NotNull(uow.CertificateRepository);

        var lazyUow = new UnitOfWork(context, null!, null!);
        Assert.NotNull(lazyUow.VehicleRepository);
        Assert.NotNull(lazyUow.CertificateRepository);

        // Cover static initializer and GenericRepository.AddAsync
        typeof(VehicleRepository).TypeInitializer?.Invoke(null, null);
        var genericVehicleRepo = new SmartParking.Vehicle.Persistence.Repositories.BaseRepository.GenericRepository<Domain.Entities.Vehicle>(context);
        var genericVehicle = Domain.Entities.Vehicle.Create(
            Guid.NewGuid(), "51F-111.22", "51F11122", "veh-51f-11122");
        await genericVehicleRepo.AddAsync(genericVehicle);
        await lazyUow.SaveChangesAsync();

        var userId = Guid.NewGuid();
        var vehicle = Domain.Entities.Vehicle.Create(
            userId, "51H-123.45", "51H12345", "veh-51h-12345",
            EngineTypes.EV, "VinFast", "VF8", "MyCar", "Black", VehicleType.Car, true);

        await vehicleRepo.AddAsync(vehicle);
        await uow.SaveChangesAsync();

        // 1. GetByIdAsync
        var byId = await vehicleRepo.GetByIdAsync(vehicle.Id);
        Assert.NotNull(byId);
        Assert.Equal("51H-123.45", byId.LicensePlate);

        // 2. GetByCodeAsync
        var byCode = await vehicleRepo.GetByCodeAsync("veh-51h-12345");
        Assert.NotNull(byCode);

        // 3. GetByIdOrCodeAsync (both guid and code)
        var byIdOrCode1 = await vehicleRepo.GetByIdOrCodeAsync(vehicle.Id.ToString());
        Assert.NotNull(byIdOrCode1);
        var byIdOrCode2 = await vehicleRepo.GetByIdOrCodeAsync("veh-51h-12345");
        Assert.NotNull(byIdOrCode2);
        var byIdOrCodeMissing = await vehicleRepo.GetByIdOrCodeAsync("nonexistent");
        Assert.Null(byIdOrCodeMissing);

        // 4. GetByNormalizedLicensePlateAsync
        var byNorm = await vehicleRepo.GetByNormalizedLicensePlateAsync(" 51h12345 ");
        Assert.NotNull(byNorm);

        // 5. GetActiveVehiclesByUserIdAsync and CountActiveVehiclesByUserIdAsync
        var activeList = await vehicleRepo.GetActiveVehiclesByUserIdAsync(userId);
        Assert.Single(activeList);
        Assert.Equal(1, await vehicleRepo.CountActiveVehiclesByUserIdAsync(userId));

        // 7. Update and Deactivate
        vehicle.Deactivate();
        vehicleRepo.Update(vehicle);
        await uow.SaveChangesAsync();

        Assert.Null(await vehicleRepo.GetByIdAsync(vehicle.Id));
        Assert.Equal(0, await vehicleRepo.CountActiveVehiclesByUserIdAsync(userId));
    }

    [Fact]
    public async Task VehicleShareRepository_ShouldPerformAllShareQueries()
    {
        using var context = new VehicleDbContext(_options);
        var shareRepo = new VehicleShareRepository(context);
        var vehicleRepo = new VehicleRepository(context);

        var ownerId = Guid.NewGuid();
        var sharedUserId = Guid.NewGuid();

        var vehicle = Domain.Entities.Vehicle.Create(
            ownerId, "51H-999.99", "51H99999", "veh-51h-99999");
        await vehicleRepo.AddAsync(vehicle);
        await vehicleRepo.SaveChangesAsync();

        var share = VehicleShare.Create(
            vehicle.Id, ownerId, sharedUserId, "friend@example.com", "Friend User");

        await shareRepo.AddAsync(share);
        await shareRepo.SaveChangesAsync();

        // 1. GetByIdAsync
        var byId = await shareRepo.GetByIdAsync(share.Id);
        Assert.NotNull(byId);

        // 2. HasActiveShareAsync
        Assert.True(await shareRepo.HasActiveShareAsync(vehicle.Id, sharedUserId));
        Assert.False(await shareRepo.HasActiveShareAsync(vehicle.Id, Guid.NewGuid()));

        // 3. GetActiveSharesByVehicleIdAsync
        var sharesByVehicle = await shareRepo.GetActiveSharesByVehicleIdAsync(vehicle.Id);
        Assert.Single(sharesByVehicle);

        // 4. GetActiveSharesByUserIdAsync
        var sharesByUser = await shareRepo.GetActiveSharesByUserIdAsync(sharedUserId);
        Assert.Single(sharesByUser);

        // 5. GetActiveShareByVehicleAndEmailAsync
        var byEmail = await shareRepo.GetActiveShareByVehicleAndEmailAsync(vehicle.Id, " FRIEND@EXAMPLE.COM ");
        Assert.NotNull(byEmail);

        // 6. CountActiveSharesByVehicleIdAsync
        Assert.Equal(1, await shareRepo.CountActiveSharesByVehicleIdAsync(vehicle.Id));

        // 7. Update share
        share.Revoke();
        shareRepo.Update(share);
        await shareRepo.SaveChangesAsync();

        Assert.False(await shareRepo.HasActiveShareAsync(vehicle.Id, sharedUserId));
    }

    [Fact]
    public async Task GenericRepository_ShouldSupportStandardOperations()
    {
        using var context = new VehicleDbContext(_options);
        var genericRepo = new GenericRepository<Domain.Entities.Vehicle>(context);

        var v1 = Domain.Entities.Vehicle.Create(Guid.NewGuid(), "51A-111.11", "51A11111", "veh-51a-11111");
        var v2 = Domain.Entities.Vehicle.Create(Guid.NewGuid(), "51A-222.22", "51A22222", "veh-51a-22222");

        // AddRangeAsync
        await genericRepo.AddRangeAsync(new List<Domain.Entities.Vehicle> { v1, v2 });
        await context.SaveChangesAsync();

        // Query and QueryIncludingDeleted
        Assert.Equal(2, await genericRepo.Query().CountAsync());
        Assert.Equal(2, await genericRepo.QueryIncludingDeleted().CountAsync());

        // Update
        v1.SetImage("vehicles/1/front.jpg");
        genericRepo.Update(v1);
        await context.SaveChangesAsync();

        // Remove
        genericRepo.Remove(v2);
        await context.SaveChangesAsync();
        Assert.Equal(1, await genericRepo.Query().CountAsync());
    }
}
