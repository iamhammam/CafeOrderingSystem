using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Domain.Service;

/// <summary>Digital pager: "Call staff", water, napkins... without placing an order.</summary>
public sealed class ServiceRequest : Entity
{
    public const int MaxNoteLength = 200;

    private ServiceRequest() { }

    public Guid SessionId { get; private set; }
    public Guid TableId { get; private set; }
    public ServiceRequestType Type { get; private set; }
    public ServiceRequestStatus Status { get; private set; }
    public string? Note { get; private set; }
    public Guid? HandledByStaffId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public bool IsOpen => Status is ServiceRequestStatus.Pending or ServiceRequestStatus.Acknowledged;

    internal static ServiceRequest Create(Guid sessionId, Guid tableId, ServiceRequestType type, string? note, DateTimeOffset now)
    {
        if (!Enum.IsDefined(type)) throw Guard.Invalid("Unknown request type.");
        var cleanNote = Guard.OptionalText(note, "Note", MaxNoteLength);
        if (type == ServiceRequestType.Other && cleanNote is null)
            throw Guard.Invalid("Please describe what you need.");

        var request = new ServiceRequest
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            TableId = tableId,
            Type = type,
            Status = ServiceRequestStatus.Pending,
            Note = cleanNote,
            CreatedAt = now
        };
        request.Raise(new ServiceRequested(tableId, sessionId, request.Id, type, now));
        return request;
    }

    public void Acknowledge(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.HandleServiceRequests);
        Move(ServiceRequestStatus.Acknowledged, actor.Id, now);
        HandledByStaffId = actor.Id;
        AcknowledgedAt = now;
    }

    public void Resolve(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.HandleServiceRequests);
        Move(ServiceRequestStatus.Resolved, actor.Id, now);
        HandledByStaffId ??= actor.Id;
        ResolvedAt = now;
    }

    /// <summary>The customer withdraws the request.</summary>
    public void Cancel(DateTimeOffset now)
    {
        Move(ServiceRequestStatus.Cancelled, null, now);
        ResolvedAt = now;
    }

    private void Move(ServiceRequestStatus next, Guid? actorId, DateTimeOffset now)
    {
        Lifecycles.ServiceRequest.EnsureCanTransition(Status, next);
        var from = Status;
        Status = next;
        Raise(new ServiceRequestStatusChanged(TableId, SessionId, Id, from, next, actorId, now));
    }
}
