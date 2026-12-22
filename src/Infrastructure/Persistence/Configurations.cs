using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Billing;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Ordering;
using CafeOrdering.Domain.Service;
using CafeOrdering.Domain.Sessions;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CafeOrdering.Infrastructure.Persistence;

// Status columns are concurrency tokens: "UPDATE ... WHERE Id = @id AND Status = @original" means two staff members
// (or a webhook and a cashier) can never both apply the same transition - the loser gets DbUpdateConcurrencyException.

internal sealed class TableConfiguration : IEntityTypeConfiguration<Table>
{
    public void Configure(EntityTypeBuilder<Table> b)
    {
        b.ToTable("Tables");
        b.HasKey(x => x.Id);
        b.Property(x => x.TableCode).HasMaxLength(32).IsRequired();
        b.Property(x => x.Zone).HasMaxLength(50).IsRequired();
        b.Property(x => x.CurrentSessionSecret).HasMaxLength(6).IsRequired();
        b.Property(x => x.Status).IsConcurrencyToken();
        b.HasIndex(x => x.TableCode).IsUnique();
        b.HasIndex(x => x.TableNumber).IsUnique();
        b.HasIndex(x => x.AssignedStaffId);
        b.Ignore(x => x.CurrentSession);

        b.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedStaffId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(x => x.Sessions).WithOne().HasForeignKey(s => s.TableId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Sessions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TableSessionConfiguration : IEntityTypeConfiguration<TableSession>
{
    public void Configure(EntityTypeBuilder<TableSession> b)
    {
        b.ToTable("TableSessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.SessionToken).HasMaxLength(128).IsRequired();
        b.Property(x => x.Status).IsConcurrencyToken();
        b.Ignore(x => x.HasUnfinishedOrders);

        b.HasIndex(x => x.SessionToken).IsUnique();
        b.HasIndex(x => new { x.TableId, x.StartedAt });
        // DB-level guarantee: at most ONE live (non-Expired = 3) session per table, even under races.
        b.HasIndex(x => x.TableId).IsUnique().HasFilter("\"Status\" <> 3").HasDatabaseName("UX_TableSessions_LiveSessionPerTable");

        b.HasMany(x => x.Orders).WithOne(o => o.Session).HasForeignKey(o => o.SessionId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Orders).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(x => x.ServiceRequests).WithOne().HasForeignKey(r => r.SessionId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.ServiceRequests).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne(x => x.Invoice).WithOne().HasForeignKey<Invoice>(i => i.SessionId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> b)
    {
        b.ToTable("Orders");
        b.HasKey(x => x.Id);
        b.Property(x => x.CancelReason).HasMaxLength(200);
        b.Property(x => x.Status).IsConcurrencyToken();
        b.Ignore(x => x.SubTotal);
        b.Ignore(x => x.PreparationTime);
        b.Ignore(x => x.ServiceDelay);

        b.HasIndex(x => x.SessionId);
        b.HasIndex(x => x.Status);
        b.HasIndex(x => x.CreatedAt);
        b.HasIndex(x => x.ServedByStaffId);
        b.HasIndex(x => x.PreparedByBaristaId);

        b.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> b)
    {
        b.ToTable("OrderItems");
        b.HasKey(x => x.Id);
        b.Property(x => x.ItemNameSnapshot).HasMaxLength(100).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(200);
        b.Property(x => x.CancelReason).HasMaxLength(200);
        b.Ignore(x => x.LineTotal);
        b.HasIndex(x => x.OrderId);
        b.HasIndex(x => x.MenuItemId);
    }
}

internal sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> b)
    {
        b.ToTable("ServiceRequests");
        b.HasKey(x => x.Id);
        b.Property(x => x.Note).HasMaxLength(200);
        b.Property(x => x.Status).IsConcurrencyToken();
        b.Ignore(x => x.IsOpen);
        b.HasIndex(x => x.SessionId);
        b.HasIndex(x => new { x.TableId, x.Status });
        b.HasIndex(x => x.HandledByStaffId);
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> b)
    {
        b.ToTable("Invoices");
        b.HasKey(x => x.Id);
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.PaymentReference).HasMaxLength(100);
        b.Property(x => x.LastGatewayEventId).HasMaxLength(100);
        b.Property(x => x.FailureReason).HasMaxLength(200);
        b.Property(x => x.PaymentStatus).IsConcurrencyToken();
        b.Ignore(x => x.TaxOrService);

        b.HasIndex(x => x.SessionId).IsUnique();
        b.HasIndex(x => x.TableId);
        b.HasIndex(x => x.PaymentStatus);
        b.HasIndex(x => x.PaymentMethod);
        b.HasIndex(x => x.PaidAt);
        b.HasIndex(x => x.ConfirmedByUserId);
        b.HasIndex(x => x.PaymentReference);
    }
}

internal sealed class MenuItemConfiguration : IEntityTypeConfiguration<MenuItem>
{
    public void Configure(EntityTypeBuilder<MenuItem> b)
    {
        b.ToTable("MenuItems");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Category).HasMaxLength(50).IsRequired();
        b.Property(x => x.ImageUrl).HasMaxLength(500);
        b.Property(x => x.DiscountPercent).HasColumnType("decimal(5,2)").HasDefaultValue(0m);
        b.HasIndex(x => x.Category);
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Role);
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
        b.Property(x => x.Details).HasMaxLength(4000);
        b.HasIndex(x => x.CreatedAt);
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasIndex(x => x.ActorId);
        b.HasIndex(x => x.Action);
    }
}

internal sealed class ProcessedGatewayEventConfiguration : IEntityTypeConfiguration<ProcessedGatewayEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedGatewayEvent> b)
    {
        b.ToTable("ProcessedGatewayEvents");
        b.HasKey(x => x.EventId);
        b.Property(x => x.EventId).HasMaxLength(100);
        b.Property(x => x.Reference).HasMaxLength(100).IsRequired();
        b.Property(x => x.Outcome).HasMaxLength(30).IsRequired();
    }
}

internal sealed class UserCredentialConfiguration : IEntityTypeConfiguration<UserCredential>
{
    public void Configure(EntityTypeBuilder<UserCredential> b)
    {
        b.ToTable("UserCredentials");
        b.HasKey(x => x.UserId);
        b.Property(x => x.UserId).ValueGeneratedNever();
        b.Property(x => x.Username).HasMaxLength(50).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(300).IsRequired();
        b.HasIndex(x => x.Username).IsUnique();
        b.HasOne<User>().WithOne().HasForeignKey<UserCredential>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
