using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Application.Common.Interfaces.Persistence;
using SmartParking.Domain.Interfaces;
using SmartParking.Persistence.Repositories;
using SmartParking.Persistence.Repositories.BaseRepository;

namespace SmartParking.Persistence;

public static class PersistenceDependencyInjection
{
    public static IServiceCollection AddPersistenceServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Sử dụng InMemory database cho việc chạy thử nghiệm và demo không phụ thuộc DB ngoài
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase("SmartParkingDb"));

        services.AddScoped(typeof(IRepository<,>), typeof(GenericRepository<,>));
        services.AddScoped(typeof(IRepository<>), typeof(GenericRepository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Đăng ký MockParkingRepository cho IParkingRepository 
        services.AddScoped<IParkingRepository, ParkingRepository>();

        return services;
    }
}
