using System.Text.Json;
using Claims.Api.Infrastructure.Messaging;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Claims.Api.Infrastructure.Persistence;

public class ClaimsDbContext(DbContextOptions<ClaimsDbContext> options) : DbContext(options)
{
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<InformationRequest> InformationRequests => Set<InformationRequest>();
    public DbSet<User> Users => Set<User>();
    public DbSet<ClaimDocument> Documents => Set<ClaimDocument>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<ClaimTimelineEntry> Timeline => Set<ClaimTimelineEntry>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Claim>(b =>
        {
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).ValueGeneratedNever();
            b.Property(c => c.Version).IsConcurrencyToken();
            b.OwnsOne(c => c.Motor);
            b.OwnsOne(c => c.Property);
            b.HasMany(c => c.InformationRequests).WithOne().HasForeignKey(r => r.ClaimId);
            b.Navigation(c => c.InformationRequests).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Ignore(c => c.DomainEvents);
            b.Ignore(c => c.IsOpen);
            b.HasIndex(c => new { c.Status, c.AssignedOfficerId });
            b.HasIndex(c => c.ClaimantId);
            // Customer-facing identifier: a (vanishingly rare) generator collision fails the save instead of duplicating.
            b.HasIndex(c => c.Reference).IsUnique();
        });

        modelBuilder.Entity<InformationRequest>(b =>
        {
            b.HasKey(r => r.Id);
            b.Property(r => r.Id).ValueGeneratedNever();
            b.Ignore(r => r.IsOpen);
        });

        modelBuilder.Entity<User>(b =>
        {
            b.HasKey(u => u.Id);
            b.Property(u => u.Id).ValueGeneratedNever();
            b.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<ClaimDocument>(b =>
        {
            b.HasKey(d => d.Id);
            b.Property(d => d.Id).ValueGeneratedNever();
            b.HasIndex(d => d.ClaimId);
        });

        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.HasKey(o => o.Id);
            b.Property(o => o.Id).ValueGeneratedNever();
            b.HasIndex(o => o.PublishedAt);
        });

        modelBuilder.Entity<ClaimTimelineEntry>(b =>
        {
            b.HasKey(t => t.Id);
            b.Property(t => t.Id).ValueGeneratedNever();
            b.HasIndex(t => new { t.ClaimId, t.OccurredAt });
        });

        modelBuilder.Entity<Notification>(b =>
        {
            b.HasKey(n => n.Id);
            b.Property(n => n.Id).ValueGeneratedNever();
            b.HasIndex(n => new { n.UserId, n.ReadAt });
        });

        modelBuilder.Entity<ProcessedMessage>(b => b.HasKey(p => new { p.EventId, p.Handler }));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CaptureDomainEvents();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CaptureDomainEvents();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // Transactional outbox: events become rows in the same SaveChanges (one transaction) as the state change.
    private void CaptureDomainEvents()
    {
        foreach (var claim in ChangeTracker.Entries<Claim>().Select(e => e.Entity).ToList())
        {
            foreach (var evt in claim.DomainEvents)
            {
                var type = evt.GetType();
                Outbox.Add(new OutboxMessage
                {
                    Id = Guid.NewGuid(),
                    ClaimId = evt.ClaimId,
                    EventType = type.Name,
                    Payload = JsonSerializer.Serialize(evt, type, EventJson.Options),
                    OccurredAt = evt.OccurredAt,
                });
                Timeline.Add(new ClaimTimelineEntry
                {
                    Id = Guid.NewGuid(),
                    ClaimId = evt.ClaimId,
                    EventType = type.Name,
                    Summary = evt.Summary,
                    OccurredAt = evt.OccurredAt,
                });
            }
            claim.ClearDomainEvents();
        }
    }
}
