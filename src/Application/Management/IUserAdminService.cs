using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Application.Management;

public sealed record CreatedUser(Guid Id, string Name, UserRole Role, string Username);

/// <summary>Manager-only user administration (implemented in Infrastructure because it also manages login credentials).</summary>
public interface IUserAdminService
{
    Task<CreatedUser> CreateAsync(Guid actorId, string name, UserRole role, string username, string password, CancellationToken ct = default);
    Task ChangeRoleAsync(Guid actorId, Guid userId, UserRole role, CancellationToken ct = default);
    Task SetActiveAsync(Guid actorId, Guid userId, bool isActive, CancellationToken ct = default);
    Task ResetPasswordAsync(Guid actorId, Guid userId, string newPassword, CancellationToken ct = default);
}
