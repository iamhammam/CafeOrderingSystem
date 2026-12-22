using CafeOrdering.Domain.Audit;

namespace CafeOrdering.Application.Abstractions;

/// <summary>For actions without a domain event (create user/table/menu item, password reset): the row is saved with the change.</summary>
public interface IAuditTrail
{
    void Record(AuditLog log);
}
