using System.Text.Json;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;

namespace CafeOrdering.Application.Auditing;

/// <summary>
/// Turns sensitive domain events into audit-log rows (reset table, cancel order/item, confirm/reject payment,
/// price/menu/role/assignment changes). Non-sensitive events map to null. Phase 2 persists the result in the
/// same transaction as the change itself.
/// </summary>
public static class AuditTrailMapper
{
    public static AuditLog? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        TableReset e => AuditLog.Create(AuditActorType.User, e.ResetByUserId,
            e.Reason == SessionEndReason.Completed ? AuditActions.TableReset : AuditActions.TableAbandon,
            "Table", e.TableId, Json(new { sessionId = e.SessionId, reason = e.Reason.ToString() }), e.OccurredAt),

        TableStaffAssigned e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.TableAssignStaff,
            "Table", e.TableId, Json(new { previousStaffId = e.PreviousStaffId, newStaffId = e.NewStaffId }), e.OccurredAt),

        OrderStatusChanged { To: OrderStatus.Cancelled, ActorId: not null } e => AuditLog.Create(AuditActorType.User, e.ActorId,
            AuditActions.OrderCancel, "Order", e.OrderId, Json(new { sessionId = e.SessionId, tableId = e.TableId, reason = e.Reason }), e.OccurredAt),

        OrderItemCancelled e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.OrderItemCancel,
            "OrderItem", e.OrderItemId, Json(new { orderId = e.OrderId, sessionId = e.SessionId, reason = e.Reason }), e.OccurredAt),

        PaymentStatusChanged { To: PaymentStatus.Paid, ActorId: not null } e => AuditLog.Create(AuditActorType.User, e.ActorId,
            AuditActions.PaymentConfirm, "Invoice", e.InvoiceId,
            Json(new { method = e.Method?.ToString(), amount = e.TotalAmount, sessionId = e.SessionId, tableId = e.TableId }), e.OccurredAt),

        PaymentStatusChanged { To: PaymentStatus.Paid, ActorId: null } e => AuditLog.Create(AuditActorType.Gateway, null,
            AuditActions.PaymentGatewaySettled, "Invoice", e.InvoiceId,
            Json(new { method = e.Method?.ToString(), amount = e.TotalAmount, sessionId = e.SessionId, tableId = e.TableId }), e.OccurredAt),

        PaymentStatusChanged { To: PaymentStatus.Failed, ActorId: not null } e => AuditLog.Create(AuditActorType.User, e.ActorId,
            AuditActions.PaymentReject, "Invoice", e.InvoiceId,
            Json(new { method = e.Method?.ToString(), amount = e.TotalAmount, reason = e.Detail }), e.OccurredAt),

        MenuItemPriceChanged e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.MenuPriceChange,
            "MenuItem", e.MenuItemId, Json(new { name = e.Name, oldPrice = e.OldPrice, newPrice = e.NewPrice }), e.OccurredAt),

        MenuItemAvailabilityChanged e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.MenuAvailabilityChange,
            "MenuItem", e.MenuItemId, Json(new { name = e.Name, isAvailable = e.IsAvailable }), e.OccurredAt),

        MenuItemNameChanged e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.MenuNameChange,
            "MenuItem", e.MenuItemId, Json(new { name = e.NewName, oldName = e.OldName, newName = e.NewName }), e.OccurredAt),

        MenuItemPhotoUploaded e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.MenuPhotoUpload,
            "MenuItem", e.MenuItemId, Json(new { name = e.Name, imageUrl = e.ImageUrl }), e.OccurredAt),

        MenuItemDiscountChanged e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.MenuDiscountChange,
            "MenuItem", e.MenuItemId, Json(new { name = e.Name, oldDiscount = e.OldDiscount, newDiscount = e.NewDiscount }), e.OccurredAt),

        UserRoleChanged e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.UserRoleChange,
            "User", e.UserId, Json(new { oldRole = e.OldRole.ToString(), newRole = e.NewRole.ToString() }), e.OccurredAt),

        UserActivationChanged e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.UserActivationChange,
            "User", e.UserId, Json(new { isActive = e.IsActive }), e.OccurredAt),

        TableDisabled e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.TableDisable,
            "Table", e.TableId, null, e.OccurredAt),

        TableEnabled e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.TableEnable,
            "Table", e.TableId, null, e.OccurredAt),

        TableDeleted e => AuditLog.Create(AuditActorType.User, e.ActorId, AuditActions.TableDelete,
            "Table", e.TableId, null, e.OccurredAt),

        _ => null
    };

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
