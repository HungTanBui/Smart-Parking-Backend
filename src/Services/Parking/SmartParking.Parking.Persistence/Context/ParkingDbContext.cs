using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Infrastructure.Persistence.Sagas;

namespace SmartParking.Parking.Infrastructure.Persistence.Context;

public class ParkingDbContext : DbContext
{
    /// <summary>
    /// Initializes a parking database context.
    /// </summary>
    /// <param name="options">The configured context options.</param>
    public ParkingDbContext(DbContextOptions<ParkingDbContext> options) : base(options)
    {
    }

    public DbSet<ParkingLot> ParkingLots => Set<ParkingLot>();
    public DbSet<ParkingFloor> ParkingFloors => Set<ParkingFloor>();
    public DbSet<ParkingZone> ParkingZones => Set<ParkingZone>();
    public DbSet<ParkingSlot> ParkingSlots => Set<ParkingSlot>();
    public DbSet<SlotStatusHistory> SlotStatusHistories => Set<SlotStatusHistory>();
    public DbSet<LotPricingPolicy> LotPricingPolicies => Set<LotPricingPolicy>();
    public DbSet<StaffAssignment> StaffAssignments => Set<StaffAssignment>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<ShiftAssignment> ShiftAssignments => Set<ShiftAssignment>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<AttendanceCorrection> AttendanceCorrections => Set<AttendanceCorrection>();
    public DbSet<AttendanceChangeLog> AttendanceChangeLogs => Set<AttendanceChangeLog>();
    public DbSet<AttendancePeriodLock> AttendancePeriodLocks => Set<AttendancePeriodLock>();
    public DbSet<FaceEnrollment> FaceEnrollments => Set<FaceEnrollment>();
    public DbSet<BookingPaymentState> BookingPaymentStates => Set<BookingPaymentState>();

    /// <summary>
    /// Configures global conventions for entity properties.
    /// </summary>
    /// <param name="configurationBuilder">The model configuration builder.</param>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // All times are stored in UTC; mark values read back as UTC so the API always returns "...Z"
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>
    /// Configures warnings for relationships involving soft-delete query filters.
    /// </summary>
    /// <param name="optionsBuilder">The context options builder.</param>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Floors, zones and slots have a soft-delete query filter. SlotStatusHistory (required link to its slot)
        // has none on purpose: the history of a deleted slot is kept and is only read through its slot.
        optionsBuilder.ConfigureWarnings(w =>
            w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));
    }

    /// <summary>
    /// Applies entity configurations from the persistence assembly.
    /// </summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ParkingDbContext).Assembly);

        // MassTransit transactional outbox/inbox tables (ADR-001): reservation events leave only after the change commits.
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
        base.OnModelCreating(modelBuilder);
    }
}
