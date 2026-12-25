using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Secuvara.Application.Audit;
using Secuvara.Application.Mail;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Blocking;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Network;
using Secuvara.Domain.Notifications;
using Secuvara.Domain.Sensors;
using Secuvara.Domain.Testing;
using Secuvara.Infrastructure.Threats;
using Secuvara.Infrastructure.Users;

namespace Secuvara.Infrastructure.Storage;

internal sealed class SecuvaraDbContext(DbContextOptions<SecuvaraDbContext> options)
    : IdentityUserContext<PanelUser, Guid>(options)
{
    /// <summary>Marks events that an alert refers to, so that retention keeps them.</summary>
    public const string IsEvidence = nameof(IsEvidence);

    public DbSet<SecurityEvent> Events => Set<SecurityEvent>();

    public DbSet<Alert> Alerts => Set<Alert>();

    public DbSet<Incident> Incidents => Set<Incident>();

    public DbSet<IncidentActivity> IncidentActivities => Set<IncidentActivity>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<SettingsRow> Settings => Set<SettingsRow>();

    public DbSet<NetworkDevice> NetworkDevices => Set<NetworkDevice>();

    public DbSet<GatewayApproval> GatewayApprovals => Set<GatewayApproval>();

    public DbSet<Recipient> Recipients => Set<Recipient>();

    public DbSet<PendingNotice> PendingNotices => Set<PendingNotice>();

    public DbSet<OutgoingMail> Mails => Set<OutgoingMail>();

    public DbSet<Webhook> Webhooks => Set<Webhook>();

    public DbSet<PendingWebhookNotice> PendingWebhookNotices => Set<PendingWebhookNotice>();

    public DbSet<AddressBlock> AddressBlocks => Set<AddressBlock>();

    public DbSet<ThreatList> ThreatLists => Set<ThreatList>();

    public DbSet<ThreatListContent> ThreatListContents => Set<ThreatListContent>();

    public DbSet<ProtectedSecret> Secrets => Set<ProtectedSecret>();

    public DbSet<Pentest> Pentests => Set<Pentest>();

    public DbSet<PentestAction> PentestActions => Set<PentestAction>();

    public DbSet<SelfTest> SelfTests => Set<SelfTest>();

    public DbSet<JoinedSensor> Sensors => Set<JoinedSensor>();

    public DbSet<SourcePosition> Positions => Set<SourcePosition>();

    // SQLite cannot compare or sort DateTimeOffset, so times are stored as UTC ticks.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<PanelUser>().ToTable("Users");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");

        modelBuilder.Entity<SecurityEvent>(entity =>
        {
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property<bool>(IsEvidence);
            entity.HasIndex(e => new { e.SensorId, e.Source, e.SourceRef }).IsUnique();
            entity.HasIndex(e => new { e.SensorId, e.OccurredAtUtc });
            entity.HasIndex(e => e.OccurredAtUtc);
        });

        modelBuilder.Entity<Alert>(entity =>
        {
            entity.Property(a => a.Id).ValueGeneratedNever();
            entity.PrimitiveCollection(a => a.EvidenceIds);
            entity.PrimitiveCollection(a => a.Links);
            entity.HasIndex(a => a.LastEventAtUtc);
            entity.HasOne<Incident>().WithMany().HasForeignKey(a => a.IncidentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Incident>(entity =>
        {
            entity.Property(i => i.Id).ValueGeneratedNever();
            entity.PrimitiveCollection(i => i.Links);
            entity.PrimitiveCollection(i => i.Hosts);
            entity.PrimitiveCollection(i => i.ReachedHosts);
            entity.HasIndex(i => i.LastSeenAtUtc);
            entity.Ignore(i => i.IsReopened);
            entity.Ignore(i => i.HasSpread);
            entity.Ignore(i => i.HostText);
        });

        modelBuilder.Entity<IncidentActivity>()
            .HasOne<Incident>().WithMany().HasForeignKey(a => a.IncidentId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<AuditEntry>().HasIndex(e => e.AtUtc);
        modelBuilder.Entity<SettingsRow>().Property(s => s.Id).ValueGeneratedNever();

        modelBuilder.Entity<NetworkDevice>().HasKey(d => new { d.SensorId, d.Interface, d.Address });
        modelBuilder.Entity<GatewayApproval>().HasKey(a => new { a.SensorId, a.Address, a.Mac });
        modelBuilder.Entity<Recipient>().HasKey(r => r.Address);
        modelBuilder.Entity<ProtectedSecret>().HasKey(s => s.Name);

        modelBuilder.Entity<PendingNotice>(entity =>
        {
            entity.HasOne<Recipient>().WithMany().HasForeignKey(n => n.RecipientAddress).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Incident>().WithMany().HasForeignKey(n => n.IncidentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Webhook>().HasKey(w => w.Name);
        modelBuilder.Entity<PendingWebhookNotice>(entity =>
        {
            entity.HasOne<Webhook>().WithMany().HasForeignKey(n => n.WebhookName).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Incident>().WithMany().HasForeignKey(n => n.IncidentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AddressBlock>().HasKey(b => b.Address);
        modelBuilder.Entity<ThreatList>().HasKey(l => l.Name);
        modelBuilder.Entity<ThreatListContent>(entity =>
        {
            entity.HasKey(c => c.Name);
            entity.HasOne<ThreatList>().WithOne().HasForeignKey<ThreatListContent>(c => c.Name).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OutgoingMail>(entity =>
        {
            entity.Property(m => m.Id).ValueGeneratedNever();
            entity.HasIndex(m => new { m.State, m.NextAttemptAtUtc });
            entity.HasIndex(m => m.CreatedAtUtc);
        });

        modelBuilder.Entity<Pentest>().PrimitiveCollection(p => p.Sources);
        modelBuilder.Entity<PentestAction>()
            .HasOne<Pentest>().WithMany().HasForeignKey(a => a.PentestId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SelfTest>(test =>
        {
            test.Ignore(t => t.Checks);
            test.OwnsOne(t => t.Login, check => check.ToJson());
            test.OwnsOne(t => t.Website, check => check.ToJson());
        });

        modelBuilder.Entity<JoinedSensor>(entity =>
        {
            // The name is compared without case, so that two machines cannot be confused.
            entity.Property(s => s.Name).UseCollation("NOCASE");
            entity.HasIndex(s => s.Name).IsUnique();
            entity.HasIndex(s => s.Fingerprint).IsUnique();
        });

        modelBuilder.Entity<SourcePosition>().HasKey(p => new { p.SensorId, p.Source });
    }

    private sealed class UtcTicksConverter()
        : ValueConverter<DateTimeOffset, long>(time => time.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
}

/// <summary>A value that is encrypted, and useless without the keys of this machine.</summary>
internal sealed class ProtectedSecret
{
    public required string Name { get; init; }

    public required string Value { get; set; }
}

internal sealed class SourcePosition
{
    public required long SensorId { get; init; }

    public required string Source { get; init; }

    public required string Position { get; set; }
}
