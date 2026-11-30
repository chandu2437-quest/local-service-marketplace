using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.DataAccess;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Providers.Managers;

public interface IMembershipManager
{
    Task<IReadOnlyList<ProviderMember>> ListAsync(Guid providerId, CancellationToken cancellationToken);
    Task<ProviderMember> AddAsync(Guid providerId, string? email, ProviderRole role, CancellationToken cancellationToken);
    Task RemoveAsync(Guid providerId, Guid userId, CancellationToken cancellationToken);
}

internal sealed class MembershipManager(
    IProviderStore store, IUserDirectory users, ICurrentActor actor, IAuditLog audit, TimeProvider clock)
    : IMembershipManager, IMembershipReader
{
    public Task<IReadOnlyDictionary<Guid, ProviderRole>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
        store.GetMembershipsOfUserAsync(userId, cancellationToken);

    public async Task<IReadOnlyList<ProviderMember>> ListAsync(Guid providerId, CancellationToken cancellationToken)
    {
        if (!actor.HasProviderRole(providerId, ProviderRole.Owner) && !actor.CanReadAllTenants) throw Errors.Forbidden();
        var memberships = await store.ListMembershipsAsync(providerId, cancellationToken);
        var people = await users.GetAsync([.. memberships.Select(m => m.UserId)], cancellationToken);
        return [.. memberships.Where(m => people.ContainsKey(m.UserId))
            .Select(m => new ProviderMember(m.UserId, people[m.UserId].Email, people[m.UserId].DisplayName, m.Role, m.CreatedAtUtc))];
    }

    public async Task<ProviderMember> AddAsync(Guid providerId, string? email, ProviderRole role, CancellationToken cancellationToken)
    {
        RequireOwner(providerId);
        new ValidationErrors().Required("email", email, 320).ThrowIfAny();
        if (!Enum.IsDefined(role)) throw Errors.Invalid("role", "Unknown role.");

        var provider = await store.FindAsync(providerId, cancellationToken) ?? throw Errors.NotFound("Provider not found.");
        var type = await store.FindTypeAsync(provider.TypeKey, cancellationToken)
                   ?? throw new InvalidOperationException($"Provider type '{provider.TypeKey}' is missing.");
        var memberships = await store.ListMembershipsAsync(providerId, cancellationToken);
        if (!type.AllowsAnotherMember(memberships.Count))
            throw Errors.Conflict($"A provider of type '{type.Name}' cannot have more than {type.MaxMembers} member(s).");

        // People join by signing in once first; invitations by email arrive with notifications.
        var user = await users.FindByEmailAsync(email!, cancellationToken)
                   ?? throw Errors.Invalid("email", "No user with this email has signed in yet.");
        if (memberships.Any(m => m.UserId == user.Id)) throw Errors.Conflict("This user is already a member.");

        var membership = new Membership
        {
            Id = Guid.CreateVersion7(), ProviderId = providerId, UserId = user.Id, Role = role, CreatedAtUtc = clock.GetUtcNow(),
        };
        store.AddMembership(membership);
        audit.Record("provider.member_added", "Provider", providerId.ToString(), data: new { userId = user.Id, role = role.ToString() });
        await store.SaveAsync(cancellationToken);
        return new ProviderMember(user.Id, user.Email, user.DisplayName, role, membership.CreatedAtUtc);
    }

    public async Task RemoveAsync(Guid providerId, Guid userId, CancellationToken cancellationToken)
    {
        RequireOwner(providerId);
        var memberships = await store.ListMembershipsAsync(providerId, cancellationToken);
        var membership = memberships.FirstOrDefault(m => m.UserId == userId) ?? throw Errors.NotFound("Member not found.");
        if (membership.Role == ProviderRole.Owner && memberships.Count(m => m.Role == ProviderRole.Owner) == 1)
            throw Errors.Conflict("A provider must keep at least one owner.");

        store.RemoveMembership(membership);
        audit.Record("provider.member_removed", "Provider", providerId.ToString(), data: new { userId });
        await store.SaveAsync(cancellationToken);
    }

    private void RequireOwner(Guid providerId)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!actor.HasProviderRole(providerId, ProviderRole.Owner) && !actor.CanWriteAllTenants) throw Errors.Forbidden();
    }
}
