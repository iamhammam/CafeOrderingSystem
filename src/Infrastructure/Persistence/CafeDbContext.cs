using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Auditing;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Billing;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Ordering;
using CafeOrdering.Domain.Service;
using CafeOrdering.Domain.Sessions;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Persistence;

public sealed class CafeDbContext : DbContext, IUnitOfWork, IAuditTrail
{
    private readonly IDomainEventDispatcher? _dispatcher;

    public CafeDbContext(DbContextOptions<CafeDbContext> options, IDomainEventDispatcher? dispatcher = null)
        : base(options)
    {
        _dispatcher = dispatcher;
    }

    public DbSet<Table> Tables => Set<Table>();
    public DbSet<TableSession> TableSessions => Set<TableSession>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<User> Users => Set<User>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ProcessedGatewayEvent> ProcessedGatewayEvents => Set<ProcessedGatewayEvent>();
    public DbSet<UserCredential> UserCredentials => Set<UserCredential>();

    /// <summary>Lets application services add an audit row that is saved in the same transaction as their change.</summary>
    public void Record(AuditLog log) => AuditLogs.Add(log);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HaveConversion<MoneyConverter>();
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CafeDbContext).Assembly);

        // Ids are assigned by the domain (Guid.NewGuid()), never by the database. Without this EF would treat
        // a new child that already has a key (reached through a navigation) as an existing row.
        var entityTypes = modelBuilder.Model.GetEntityTypes()
            .Where(t => typeof(Entity).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .ToList();
        foreach (var clrType in entityTypes)
            modelBuilder.Entity(clrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
    }

    /// <summary>
    /// 1) collects domain events of every tracked entity, 2) turns the sensitive ones into AuditLog rows that are saved in the
    /// SAME transaction as the change, 3) after a successful commit clears and dispatches the events (real-time layer).
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var entities = ChangeTracker.Entries<Entity>()
            .Where(e => e.State != EntityState.Detached)
            .Select(e => e.Entity)
            .ToList();
        var events = entities.SelectMany(e => e.DomainEvents).ToList();

        foreach (var domainEvent in events)
        {
            var log = AuditTrailMapper.Map(domainEvent);
            if (log is not null) AuditLogs.Add(log);
        }

        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

        foreach (var entity in entities) entity.ClearDomainEvents();
        if (_dispatcher is not null && events.Count > 0)
            await _dispatcher.DispatchAsync(events, cancellationToken);

        return result;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync so audit rows and domain events are processed.");
}
