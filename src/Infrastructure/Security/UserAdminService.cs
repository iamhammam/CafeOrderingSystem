using System.Text.Json;
using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Common;
using CafeOrdering.Application.Management;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Users;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Security;

public sealed class UserAdminService : IUserAdminService
{
    private readonly CafeDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _clock;

    public UserAdminService(CafeDbContext db, IPasswordHasher hasher, TimeProvider clock)
    {
        _db = db;
        _hasher = hasher;
        _clock = clock;
    }

    public async Task<CreatedUser> CreateAsync(Guid actorId, string name, UserRole role, string username, string password, CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        actor.EnsureCan(Permission.ManageUsers);
        EnsurePassword(password);

        var normalized = UserCredential.Normalize(username);
        if (await _db.UserCredentials.AnyAsync(c => c.Username == normalized, ct))
            throw new DomainException(DomainErrors.Duplicate, "That username is already taken.");

        var user = User.Create(name, role);
        UserCredential credential;
        try
        {
            credential = UserCredential.Create(user.Id, normalized, _hasher.Hash(password), _clock.GetUtcNow());
        }
        catch (ArgumentException ex)
        {
            throw new DomainException(DomainErrors.Validation, ex.Message);
        }

        _db.Users.Add(user);
        _db.UserCredentials.Add(credential);
        _db.AuditLogs.Add(AuditLog.Create(AuditActorType.User, actor.Id, AuditActions.UserCreate, "User", user.Id,
            JsonSerializer.Serialize(new { name = user.Name, role = user.Role.ToString(), username = credential.Username }), _clock.GetUtcNow()));
        await _db.SaveChangesAsync(ct);
        return new CreatedUser(user.Id, user.Name, user.Role, credential.Username);
    }

    public async Task ChangeRoleAsync(Guid actorId, Guid userId, UserRole role, CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        var user = await RequireUserAsync(userId, ct);
        user.ChangeRole(actor, role, _clock.GetUtcNow()); // domain event -> audit row
        await _db.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(Guid actorId, Guid userId, bool isActive, CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        var user = await RequireUserAsync(userId, ct);
        user.SetActive(actor, isActive, _clock.GetUtcNow());
        await _db.SaveChangesAsync(ct);
    }

    public async Task ResetPasswordAsync(Guid actorId, Guid userId, string newPassword, CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        actor.EnsureCan(Permission.ManageUsers);
        EnsurePassword(newPassword);

        var credential = await _db.UserCredentials.FirstOrDefaultAsync(c => c.UserId == userId, ct)
                         ?? throw new NotFoundException("This user has no login.");
        credential.ChangePassword(_hasher.Hash(newPassword), _clock.GetUtcNow()); // also clears any lockout
        _db.AuditLogs.Add(AuditLog.Create(AuditActorType.User, actor.Id, AuditActions.UserPasswordReset, "User", userId, null, _clock.GetUtcNow()));
        await _db.SaveChangesAsync(ct);
    }

    private static void EnsurePassword(string password)
    {
        if (!PasswordPolicy.IsAcceptable(password))
            throw new DomainException(DomainErrors.Validation, $"The password must be at least {PasswordPolicy.MinLength} characters.");
    }

    private async Task<User> RequireUserAsync(Guid id, CancellationToken ct) =>
        await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException("User not found.");
}
