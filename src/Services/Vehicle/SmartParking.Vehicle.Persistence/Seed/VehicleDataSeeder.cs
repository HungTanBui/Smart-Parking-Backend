using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;

namespace SmartParking.Vehicle.Infrastructure.Persistence.Seed;

public static class VehicleDataSeeder
{
    public static async Task SeedAsync(VehicleDbContext context)
    {
        if (await context.Vehicles.AnyAsync())
        {
            return;
        }

        // Default test owner user ID (can be mapped to seeded admin or standard user)
        // From SmartParking.Identity DefaultAdmin
        var defaultAdminUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");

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
