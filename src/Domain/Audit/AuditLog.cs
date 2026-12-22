using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Domain.Audit;

public static class AuditActions
{
    public const string MenuCreate = "MenuItem.Create";
    public const string TableCreate = "Table.Create";
    public const string UserCreate = "User.Create";
    public const string UserPasswordReset = "User.PasswordReset";
    public const string TableReset = "Table.Reset";
    public const string TableAbandon = "Table.Abandon";
    public const string TableAssignStaff = "Table.AssignStaff";
    public const string OrderCancel = "Order.Cancel";
    public const string OrderItemCancel = "OrderItem.Cancel";
    public const string PaymentConfirm = "Payment.Confirm";
    public const string PaymentReject = "Payment.Reject";
    public const string PaymentGatewaySettled = "Payment.GatewaySettled";
    public const string PaymentOrphaned = "Payment.Orphaned";
    public const string MenuPriceChange = "MenuItem.PriceChange";
    public const string MenuAvailabilityChange = "MenuItem.AvailabilityChange";
    public const string MenuNameChange = "MenuItem.NameChange";
    public const string MenuPhotoUpload = "MenuItem.PhotoUpload";
    public const string MenuDiscountChange = "MenuItem.DiscountChange";
    public const string UserRoleChange = "User.RoleChange";
    public const string UserActivationChange = "User.ActivationChange";
    public const string TableDisable = "Table.Disable";
    public const string TableEnable = "Table.Enable";
    public const string TableDelete = "Table.Delete";
}

public sealed class AuditLog : Entity
{
    private AuditLog() { }

    public AuditActorType ActorType { get; private set; }
    public Guid? ActorId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public Guid? EntityId { get; private set; }
    public string? Details { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static AuditLog Create(
        AuditActorType actorType, Guid? actorId, string action, string entityType,
        Guid? entityId, string? details, DateTimeOffset now)
    {
        return new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorType = actorType,
            ActorId = actorId,
            Action = Guard.NotBlank(action, "Action", 100),
            EntityType = Guard.NotBlank(entityType, "EntityType", 100),
            EntityId = entityId,
            Details = details,
            CreatedAt = now
        };
    }
}
