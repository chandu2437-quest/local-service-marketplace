using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.Configuration;
using Marketplace.Modules.Identity.DataAccess;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Identity.Managers;

public interface IIdentityManager
{
    /// <summary>
    /// Turns a verified token into the current actor: finds or creates the user, loads
    /// roles and memberships from the database, and signs the request's actor in.
    /// </summary>
    Task SignInAsync(ExternalIdentity identity, CancellationToken cancellationToken);

    Task<CurrentUserProfile> GetCurrentProfileAsync(CancellationToken cancellationToken);
}

internal sealed class IdentityManager(
    IUserStore users, IMembershipReader memberships, ActorContext actor,
    IOptions<AuthOptions> options, TimeProvider clock) : IIdentityManager
{
    public async Task SignInAsync(ExternalIdentity identity, CancellationToken cancellationToken)
    {
        var user = await users.FindBySubjectAsync(identity.Subject, cancellationToken)
                   ?? await ProvisionAsync(identity, cancellationToken);

        // Staff powers only apply with MFA; without it the caller is treated as a regular user.
        var role = user.PlatformRole;
        if (role != PlatformRole.None && options.Value.RequireAdminMfa && !identity.HasMfa) role = PlatformRole.None;

        actor.SignIn(user.Id, role, identity.HasMfa, await memberships.GetForUserAsync(user.Id, cancellationToken));
    }

    private async Task<User> ProvisionAsync(ExternalIdentity identity, CancellationToken cancellationToken)
    {
        var email = ExternalIdentity.NormalizeEmail(identity.Email);
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            IdentitySubject = identity.Subject,
            Email = email,
            DisplayName = string.IsNullOrWhiteSpace(identity.DisplayName) ? email : identity.DisplayName.Trim(),
            PlatformRole = PlatformRole.None,
            CreatedAtUtc = clock.GetUtcNow(),
        };
        users.Add(user);
        try
        {
            await users.SaveAsync(cancellationToken);
            return user;
        }
        catch (DbUpdateException)
        {
            // Either a concurrent first request of the same user, or the email belongs to another identity.
            users.Detach(user);
            return await users.FindBySubjectAsync(identity.Subject, cancellationToken)
                   ?? throw Errors.Conflict("This email is already linked to a different sign-in.", ErrorCodes.IdentityConflict);
        }
    }

    public async Task<CurrentUserProfile> GetCurrentProfileAsync(CancellationToken cancellationToken)
    {
        var userId = actor.UserId ?? throw Errors.Unauthenticated();
        var user = await users.FindAsync(userId, cancellationToken) ?? throw Errors.Unauthenticated();
        return new CurrentUserProfile(user.ToAccount(), actor.PlatformRole, actor.HasMfa, actor.Memberships);
    }
}

internal static class UserMapping
{
    public static UserAccount ToAccount(this User user) =>
        new(user.Id, user.Email, user.DisplayName, user.PlatformRole, user.CreatedAtUtc);
}
