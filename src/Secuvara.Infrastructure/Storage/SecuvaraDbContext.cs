using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Infrastructure.Storage;

internal sealed class SecuvaraDbContext(DbContextOptions<SecuvaraDbContext> options) : DbContext(options)
{
    /// <summary>Marks events that an alert refers to, so that retention keeps them.</summary>
    public const string IsEvidence = nameof(IsEvidence);

    public DbSet<SecurityEvent> Events => Set<SecurityEvent>();

    public DbSet<Alert> Alerts => Set<Alert>();

    public DbSet<Incident> Incidents => Set<Incident>();

    public DbSet<SourcePosition> Positions => Set<SourcePosition>();

    // SQLite cannot compare or sort DateTimeOffset, so times are stored as UTC ticks.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SecurityEvent>(entity =>
        {
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property<bool>(IsEvidence);
            entity.HasIndex(e => new { e.Source, e.SourceRef }).IsUnique();
            entity.HasIndex(e => e.OccurredAtUtc);
        });

        modelBuilder.Entity<Alert>(entity =>
        {
            entity.Property(a => a.Id).ValueGeneratedNever();
            entity.PrimitiveCollection(a => a.EvidenceIds);
            entity.HasIndex(a => a.LastEventAtUtc);
            entity.HasOne<Incident>().WithMany().HasForeignKey(a => a.IncidentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Incident>(entity =>
        {
            entity.Property(i => i.Id).ValueGeneratedNever();
            entity.HasIndex(i => new { i.GroupKey, i.LastSeenAtUtc });
            entity.HasIndex(i => i.LastSeenAtUtc);
        });

        modelBuilder.Entity<SourcePosition>().HasKey(p => p.Source);
    }

    private sealed class UtcTicksConverter()
        : ValueConverter<DateTimeOffset, long>(time => time.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
}

internal sealed class SourcePosition
{
    public required string Source { get; init; }

    public required string Position { get; set; }
}
