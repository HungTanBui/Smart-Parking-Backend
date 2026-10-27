using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Persistence.Context;

public class SessionDbContext : DbContext
{
    public SessionDbContext(DbContextOptions<SessionDbContext> options) : base(options)
    {
    }

    public DbSet<ParkingSession> ParkingSessions => Set<ParkingSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SessionDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
