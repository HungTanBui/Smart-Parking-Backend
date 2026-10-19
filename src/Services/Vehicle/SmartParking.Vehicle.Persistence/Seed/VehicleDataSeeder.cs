using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;

namespace SmartParking.Vehicle.Infrastructure.Persistence.Seed;

public static class VehicleDataSeeder
{
    /// <summary>
    /// Development sample data. The owner must be an existing Identity user id
    /// (VehicleSettings:SeedOwnerUserId); nothing is seeded when it is not set.
    /// </summary>
    public static async Task SeedAsync(VehicleDbContext context, Guid? ownerUserId)
    {
        if (ownerUserId is not { } defaultAdminUserId || defaultAdminUserId == Guid.Empty)
        {
            return;
        }

        if (await context.Vehicles.AnyAsync())
        {
            return;
        }

        var vehicles = new[]
        {
            Domain.Entities.Vehicle.Create(
                userId: defaultAdminUserId,
                licensePlate: "51H-123.45",
                normalizedLicensePlate: "51H12345",
                vehicleCode: "veh-51h-12345",
                engineType: EngineTypes.EV,
                vehicleBrand: "VinFast",
                vehicleModel: "VF 8",
                customName: "Xe gia đình",
                vehicleColor: "Đen Obsidian",
                vehicleType: VehicleType.Car,
                autoPayment: true
            ),
            Domain.Entities.Vehicle.Create(
                userId: defaultAdminUserId,
                licensePlate: "51K-928.11",
                normalizedLicensePlate: "51K92811",
                vehicleCode: "veh-51k-92811",
                engineType: EngineTypes.GasOil,
                vehicleBrand: "Mazda",
                vehicleModel: "CX-5",
                customName: "Xe đi làm",
                vehicleColor: "Đỏ Soul Red",
                vehicleType: VehicleType.Car,
                autoPayment: false
            )
        };

        await context.Vehicles.AddRangeAsync(vehicles);
        await context.SaveChangesAsync();
    }
}
