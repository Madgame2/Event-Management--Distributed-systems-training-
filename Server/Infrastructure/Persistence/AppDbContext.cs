using System.Text.Json;
using Server.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;


namespace Server.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
{
    public DbSet<ReplicationChange> ReplicationChanges
        => Set<ReplicationChange>();

    public DbSet<AppliedReplicationChange> AppliedReplicationChanges
        => Set<AppliedReplicationChange>();

    public DbSet<Event> Events => Set<Event>();
    public DbSet<Registration> Registrations => Set<Registration>();
    public DbSet<Ticket> Tickets => Set<Ticket>();

    private readonly DatabaseConnectionProvider _connectionProvider;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        DatabaseConnectionProvider connectionProvider)
        : base(options)
    {
        _connectionProvider = connectionProvider;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Event>(entity =>
        {
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Title)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(e => e.StartDate)
                .IsRequired();

            entity.Property(e => e.MaxCapacity)
                .IsRequired();

            entity.HasMany(e => e.Registrations)
                .WithOne()
                .HasForeignKey(r => r.EventId);

            entity.HasMany(e => e.Registrations)
                .WithOne()
                .HasForeignKey(r => r.EventId)
                .Metadata
                .PrincipalToDependent!
                .SetField("_registrations");
        });

        modelBuilder.Entity<Registration>(entity => { entity.HasKey(r => r.Id); });

        modelBuilder.Entity<Ticket>(entity =>
        {
            entity.HasKey(t => t.Id);

            entity.Property(t => t.TicketCode)
                .IsRequired()
                .HasMaxLength(13);

            entity.HasIndex(t => t.TicketCode)
                .IsUnique();

            entity.HasIndex(t => t.RegistrationId);
        });


        modelBuilder.Entity<ReplicationChange>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.HasIndex(x => x.OperationId)
                .IsUnique();

            entity.Property(x => x.SourceNode)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(x => x.EntityType)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(x => x.Operation)
                .IsRequired()
                .HasMaxLength(20);

            entity.Property(x => x.Payload)
                .IsRequired();

            entity.HasIndex(x => new
            {
                x.SourceNode,
                x.CreatedAtUtc
            });
        });

        modelBuilder.Entity<AppliedReplicationChange>(entity => { entity.HasKey(x => x.OperationId); });
    }

    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();

        var entries = ChangeTracker.Entries()
            .Where(e =>
                e.State is EntityState.Added or EntityState.Modified
                && e.Entity is Event or Registration or Ticket)
            .ToList();

        foreach (var entry in entries)
        {
            var change = CreateReplicationChange(entry);

            await ReplicationChanges.AddAsync(
                change,
                cancellationToken);
        }

        return await base.SaveChangesAsync(cancellationToken);
    }

    private ReplicationChange CreateReplicationChange(
        EntityEntry entry)
    {
        string entityType;
        Guid entityId;
        object payload;

        switch (entry.Entity)
        {
            case Event e:
                entityType = nameof(Event);
                entityId = e.Id;
                payload = new
                {
                    e.Id,
                    e.Title,
                    e.StartDate,
                    e.VenueId,
                    e.MaxCapacity
                };
                break;

            case Registration r:
                entityType = nameof(Registration);
                entityId = r.Id;
                payload = new
                {
                    r.Id,
                    r.EventId,
                    r.ParticipantId,
                    Status = (int)r.Status,
                    r.RegisteredAt
                };
                break;

            case Ticket t:
                entityType = nameof(Ticket);
                entityId = t.Id;
                payload = new
                {
                    t.Id,
                    t.RegistrationId,
                    t.TicketCode,
                    Status = (int)t.Status
                };
                break;

            default:
                throw new InvalidOperationException(
                    "Неподдерживаемая сущность репликации.");
        }

        return new ReplicationChange
        {
            OperationId = Guid.NewGuid(),
            SourceNode = _connectionProvider.ActiveRole.ToString(),
            EntityType = entityType,
            EntityId = entityId,
            Operation = entry.State == EntityState.Added
                ? "Insert"
                : "Update",
            Payload = JsonSerializer.Serialize(payload),
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}