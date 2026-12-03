using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Shared.Infrastructure.Auditing;

/// <summary>Same table shape in every service database. Apply from the service DbContext's OnModelCreating.</summary>
public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs", t => t.HasCheckConstraint("CK_AuditLogs_Changes", "[Changes] IS NULL OR ISJSON([Changes]) = 1"));
        b.HasKey(x => x.Id);
        b.Property(x => x.OccurredAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
        b.Property(x => x.ActorRole).HasMaxLength(30).IsUnicode(false);
        b.Property(x => x.Module).HasMaxLength(30).IsUnicode(false).IsRequired();
        b.Property(x => x.Action).HasMaxLength(60).IsUnicode(false).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(60).IsUnicode(false).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(64).IsUnicode(false).IsRequired();
        b.Property(x => x.Outcome).HasConversion<byte>();
        b.Property(x => x.ErrorCode).HasMaxLength(50).IsUnicode(false);
        b.Property(x => x.Reason).HasMaxLength(AuditLog.MaxReasonLength);
        b.Property(x => x.IpAddress).HasMaxLength(45).IsUnicode(false);
        b.Property(x => x.UserAgent).HasMaxLength(AuditLog.MaxUserAgentLength);
        b.Property(x => x.CorrelationId).HasMaxLength(64).IsUnicode(false);

        b.HasIndex(x => new { x.LotId, x.OccurredAtUtc }).HasDatabaseName("IX_AuditLogs_Lot_At")
            .IsDescending(false, true).HasFilter("[LotId] IS NOT NULL");
        b.HasIndex(x => new { x.ActorUserId, x.OccurredAtUtc }).HasDatabaseName("IX_AuditLogs_Actor_At")
            .IsDescending(false, true).HasFilter("[ActorUserId] IS NOT NULL");
        b.HasIndex(x => new { x.EntityType, x.EntityId, x.OccurredAtUtc }).HasDatabaseName("IX_AuditLogs_Entity")
            .IsDescending(false, false, true);
    }
}

public static class AuditingServiceCollectionExtensions
{
    /// <summary>Registers the request audit context, the trail that writes into <typeparamref name="TContext"/> and the reader.</summary>
    /// <typeparam name="TContext">DbContext that owns the AuditLogs table.</typeparam>
    /// <param name="services">Service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddAuditTrail<TContext>(this IServiceCollection services) where TContext : DbContext
    {
        services.AddHttpContextAccessor();
        // One instance per scope, so an actor named through IAuditActorOverride is the one IAuditContext reads.
        services.AddScoped<HttpAuditContext>();
        services.AddScoped<IAuditContext>(sp => sp.GetRequiredService<HttpAuditContext>());
        services.AddScoped<IAuditActorOverride>(sp => sp.GetRequiredService<HttpAuditContext>());
        services.AddScoped<IAuditTrail, AuditTrail<TContext>>();
        services.AddScoped<IAuditLogReader, AuditLogReader<TContext>>();
        return services;
    }
}
