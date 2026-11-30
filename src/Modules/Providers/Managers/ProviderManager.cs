using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.DataAccess;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Providers.Managers;

public interface IProviderManager
{
    Task<IReadOnlyList<ProviderType>> ListTypesAsync(CancellationToken cancellationToken);
    Task<ProviderPublicProfile> GetPublicProfileAsync(string slug, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderSummary>> ListMineAsync(CancellationToken cancellationToken);
    Task<ProviderWorkspace> CreateAsync(NewProvider input, CancellationToken cancellationToken);
    Task<ProviderWorkspace> GetWorkspaceAsync(Guid providerId, CancellationToken cancellationToken);
    Task<ProviderWorkspace> UpdateProfileAsync(Guid providerId, ProviderProfileChanges changes, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderAdminSummary>> ListForAdminAsync(ProviderStatus? status, string? search, int? limit, CancellationToken cancellationToken);
}

internal sealed class ProviderManager(
    IProviderStore store, ICurrentActor actor, ActorContext actorContext, IAuditLog audit, TimeProvider clock)
    : IProviderManager
{
    public Task<IReadOnlyList<ProviderType>> ListTypesAsync(CancellationToken cancellationToken) =>
        store.ListTypesAsync(cancellationToken);

    public async Task<ProviderPublicProfile> GetPublicProfileAsync(string slug, CancellationToken cancellationToken) =>
        await store.FindPublicProfileAsync(slug, cancellationToken) ?? throw Errors.NotFound("Provider not found.");

    public async Task<IReadOnlyList<ProviderSummary>> ListMineAsync(CancellationToken cancellationToken)
    {
        RequireUser();
        var providers = await store.GetManyAsync([.. actor.Memberships.Keys], cancellationToken);
        return [.. providers.Select(p => new ProviderSummary(p.Id, p.Slug, p.DisplayName, p.TypeKey, p.Status, RoleIn(p.Id)))];
    }

    public async Task<ProviderWorkspace> CreateAsync(NewProvider input, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var errors = new ValidationErrors();
        ProviderRules.ValidateProfile(errors, input.DisplayName, about: null, input.TimeZoneId);
        var type = string.IsNullOrWhiteSpace(input.TypeKey) ? null : await store.FindTypeAsync(input.TypeKey, cancellationToken);
        if (type is null) errors.Add("typeKey", "Unknown provider type.");
        var baseSlug = Slug.From(input.DisplayName);
        if (!errors.Any && baseSlug.Length == 0) errors.Add("displayName", "Use at least one letter or digit.");
        errors.ThrowIfAny();

        var now = clock.GetUtcNow();
        var provider = new Provider
        {
            Id = Guid.CreateVersion7(),
            TypeKey = type!.Key,
            Slug = await UniqueSlugAsync(baseSlug, cancellationToken),
            DisplayName = input.DisplayName!.Trim(),
            Status = ProviderStatus.Draft,
            TimeZoneId = input.TimeZoneId!,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        var verification = new ProviderVerification
        {
            Id = Guid.CreateVersion7(), ProviderId = provider.Id, Status = VerificationStatus.NotSubmitted,
        };
        store.Add(provider, verification, new Membership
        {
            Id = Guid.CreateVersion7(), ProviderId = provider.Id, UserId = userId, Role = ProviderRole.Owner, CreatedAtUtc = now,
        });
        audit.Record("provider.created", "Provider", provider.Id.ToString(), data: new { provider.TypeKey, provider.Slug });
        await store.SaveAsync(cancellationToken);

        actorContext.GrantMembership(provider.Id, ProviderRole.Owner);
        return ToWorkspace(provider, verification);
    }

    public async Task<ProviderWorkspace> GetWorkspaceAsync(Guid providerId, CancellationToken cancellationToken)
    {
        RequireUser();
        if (!actor.HasProviderRole(providerId, ProviderRole.Staff) && !actor.CanReadAllTenants) throw Errors.Forbidden();
        var provider = await store.FindAsync(providerId, cancellationToken) ?? throw Errors.NotFound("Provider not found.");

        var seesVerification = actor.HasProviderRole(providerId, ProviderRole.Owner) || actor.CanReadAllTenants;
        var verification = seesVerification ? await store.FindVerificationAsync(providerId, cancellationToken) : null;
        return ToWorkspace(provider, verification);
    }

    public async Task<ProviderWorkspace> UpdateProfileAsync(Guid providerId, ProviderProfileChanges changes, CancellationToken cancellationToken)
    {
        RequireUser();
        if (!actor.HasProviderRole(providerId, ProviderRole.Owner) && !actor.CanWriteAllTenants) throw Errors.Forbidden();

        var errors = new ValidationErrors();
        ProviderRules.ValidateProfile(errors, changes.DisplayName, changes.About, changes.TimeZoneId);
        errors.ThrowIfAny();
        var rowVersion = ProviderRules.ParseRowVersion(changes.RowVersion);

        var provider = await store.FindAsync(providerId, cancellationToken) ?? throw Errors.NotFound("Provider not found.");
        store.SetOriginalRowVersion(provider, rowVersion);
        provider.DisplayName = changes.DisplayName!.Trim();
        provider.About = string.IsNullOrWhiteSpace(changes.About) ? null : changes.About.Trim();
        provider.TimeZoneId = changes.TimeZoneId!;
        provider.UpdatedAtUtc = clock.GetUtcNow();
        audit.Record("provider.profile_updated", "Provider", provider.Id.ToString());
        try
        {
            await store.SaveAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Errors.Stale();
        }

        return ToWorkspace(provider, await store.FindVerificationAsync(providerId, cancellationToken));
    }

    public async Task<IReadOnlyList<ProviderAdminSummary>> ListForAdminAsync(ProviderStatus? status, string? search, int? limit, CancellationToken cancellationToken)
    {
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
        if (status is not null && !Enum.IsDefined(status.Value)) throw Errors.Invalid("status", "Unknown status.");
        if (search is { Length: > 100 }) throw Errors.Invalid("search", "Must be 100 characters or fewer.");
        return await store.ListForAdminAsync(status, search, Math.Clamp(limit ?? 50, 1, 200), cancellationToken);
    }

    private Guid RequireUser() => actor.UserId ?? throw Errors.Unauthenticated();

    private ProviderRole? RoleIn(Guid providerId) =>
        actor.Memberships.TryGetValue(providerId, out var role) ? role : null;

    private async Task<string> UniqueSlugAsync(string baseSlug, CancellationToken cancellationToken)
    {
        // The unique index is the real guarantee; this just picks a free, readable slug.
        var candidate = baseSlug;
        for (var suffix = 2; await store.SlugExistsAsync(candidate, cancellationToken); suffix++)
        {
            var tail = $"-{suffix}";
            candidate = baseSlug[..Math.Min(baseSlug.Length, Slug.MaxLength - tail.Length)] + tail;
        }
        return candidate;
    }

    private ProviderWorkspace ToWorkspace(Provider provider, ProviderVerification? verification) =>
        new(provider.Id, provider.Slug, provider.DisplayName, provider.About, provider.TypeKey, provider.Status,
            provider.TimeZoneId, RoleIn(provider.Id), Convert.ToBase64String(provider.RowVersion),
            verification is null
                ? null
                : new VerificationDetails(verification.Status, verification.LegalName, verification.LicenseNumber,
                    verification.InsuranceReference, verification.SubmittedAtUtc, verification.ReviewReason, verification.ReviewedAtUtc));
}
