using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;

namespace CafeOrdering.Domain.Users;

public sealed class User : Entity
{
    private User() { }

    public string Name { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; }

    public static User Create(string name, UserRole role)
    {
        if (!Enum.IsDefined(role)) throw Guard.Invalid("Unknown role.");
        return new User
        {
            Id = Guid.NewGuid(),
            Name = Guard.NotBlank(name, "Name", 100),
            Role = role,
            IsActive = true
        };
    }

    public bool Can(Permission permission) => IsActive && RolePolicy.Can(Role, permission);

    public void EnsureCan(Permission permission)
    {
        if (!Can(permission))
            throw new DomainException(DomainErrors.Forbidden, $"{Name} ({Role}) is not allowed to perform this action ({permission}).");
    }

    public void ChangeRole(User actor, UserRole newRole, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageUsers);
        if (!Enum.IsDefined(newRole)) throw Guard.Invalid("Unknown role.");
        if (actor.Id == Id) throw new DomainException(DomainErrors.Forbidden, "You cannot change your own role.");
        if (newRole == Role) return;

        var old = Role;
        Role = newRole;
        Raise(new UserRoleChanged(Id, old, newRole, actor.Id, now));
    }

    public void SetActive(User actor, bool isActive, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageUsers);
        if (actor.Id == Id) throw new DomainException(DomainErrors.Forbidden, "You cannot change your own activation state.");
        if (isActive == IsActive) return;

        IsActive = isActive;
        Raise(new UserActivationChanged(Id, isActive, actor.Id, now));
    }
}
