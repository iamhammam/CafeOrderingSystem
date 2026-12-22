using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Domain.Events;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}

// ---- Table / session ----
public sealed record TableStatusChanged(Guid TableId, TableStatus From, TableStatus To, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record SessionStarted(Guid TableId, Guid SessionId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record TableReset(Guid TableId, Guid SessionId, SessionEndReason Reason, Guid ResetByUserId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record TableStaffAssigned(Guid TableId, Guid? PreviousStaffId, Guid? NewStaffId, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;

// ---- Orders ----
public sealed record OrderPlaced(Guid TableId, Guid SessionId, Guid OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record OrderStatusChanged(Guid TableId, Guid SessionId, Guid OrderId, OrderStatus From, OrderStatus To, Guid? ActorId, string? Reason, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record OrderItemCancelled(Guid TableId, Guid SessionId, Guid OrderId, Guid OrderItemId, Guid ActorId, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

// ---- Service requests (digital pager) ----
public sealed record ServiceRequested(Guid TableId, Guid SessionId, Guid ServiceRequestId, ServiceRequestType Type, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record ServiceRequestStatusChanged(Guid TableId, Guid SessionId, Guid ServiceRequestId, ServiceRequestStatus From, ServiceRequestStatus To, Guid? ActorId, DateTimeOffset OccurredAt) : IDomainEvent;

// ---- Billing ----
public sealed record BillRequested(Guid TableId, Guid SessionId, Guid InvoiceId, decimal TotalAmount, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record BillReopened(Guid TableId, Guid SessionId, Guid InvoiceId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record PaymentMethodChosen(Guid TableId, Guid SessionId, Guid InvoiceId, PaymentMethod Method, decimal TotalAmount, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record PaymentStatusChanged(Guid TableId, Guid SessionId, Guid InvoiceId, PaymentMethod? Method, PaymentStatus From, PaymentStatus To, decimal TotalAmount, Guid? ActorId, string? Detail, DateTimeOffset OccurredAt) : IDomainEvent;

// ---- Management ----
public sealed record MenuItemPriceChanged(Guid MenuItemId, string Name, decimal OldPrice, decimal NewPrice, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record MenuItemAvailabilityChanged(Guid MenuItemId, string Name, bool IsAvailable, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record MenuItemNameChanged(Guid MenuItemId, string OldName, string NewName, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record MenuItemPhotoUploaded(Guid MenuItemId, string Name, string ImageUrl, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record MenuItemDiscountChanged(Guid MenuItemId, string Name, decimal OldDiscount, decimal NewDiscount, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record UserRoleChanged(Guid UserId, UserRole OldRole, UserRole NewRole, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record UserActivationChanged(Guid UserId, bool IsActive, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record TableDisabled(Guid TableId, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record TableEnabled(Guid TableId, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record TableDeleted(Guid TableId, Guid ActorId, DateTimeOffset OccurredAt) : IDomainEvent;
