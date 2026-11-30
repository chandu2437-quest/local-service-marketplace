using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.DataAccess;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Identity.Managers;

public interface IUserAdminManager
{
    Task<IReadOnlyList<UserAccount>> ListAsync(string? search, int? limit, CancellationToken cancellationToken);
    Task<UserAccount> SetPlatformRoleAsync(Guid userId, PlatformRole role, string? reason, CancellationToken cancellationToken);
}

internal sealed class UserAdminManager(IUserStore users, ICurrentActor actor, IAuditLog audit) : IUserAdminManager
{
    private const int MaxPageSize = 200;

    public async Task<IReadOnlyList<UserAccount>> ListAsync(string? search, int? limit, CancellationToken cancellationToken)
    {
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
        return await users.ListAsync(search, Math.Clamp(limit ?? 50, 1, MaxPageSize), cancellationToken);
    }

    public async Task<UserAccount> SetPlatformRoleAsync(Guid userId, PlatformRole role, string? reason, CancellationToken cancellationToken)
    {
        if (actor.PlatformRole != PlatformRole.Admin) throw Errors.Forbidden();
        new ValidationErrors().Required("reason", reason, 1000).ThrowIfAny();
        if (!Enum.IsDefined(role)) throw Errors.Invalid("role", "Unknown role.");
        if (userId == actor.UserId) throw Errors.Conflict("You cannot change your own platform role.");

        var user = await users.FindAsync(userId, cancellationToken) ?? throw Errors.NotFound("User not found.");
        var previous = user.PlatformRole;
        if (previous != role)
        {
            user.PlatformRole = role;
            audit.Record("user.platform_role_changed", "User", user.Id.ToString(), reason!.Trim(),
                new { from = previous.ToString(), to = role.ToString() });
            await users.SaveAsync(cancellationToken);
        }
        return user.ToAccount();
    }
}
