namespace Marketplace.SharedKernel.Auth;

/// <summary>
/// The caller of the current unit of work. Resolved once per request from the verified
/// identity token plus the database (roles and memberships are never trusted from claims).
/// </summary>
public interface ICurrentActor
{
    bool IsAuthenticated { get; }
    /// <summary>Internal user id; null for guests and for system work.</summary>
    Guid? UserId { get; }
    PlatformRole PlatformRole { get; }
    /// <summary>True when the identity provider asserted multi-factor authentication.</summary>
    bool HasMfa { get; }
    /// <summary>Provider (tenant) memberships of the caller.</summary>
    IReadOnlyDictionary<Guid, ProviderRole> Memberships { get; }
    /// <summary>True for trusted non-request work: migrations, seeding, background jobs.</summary>
    bool IsSystem { get; }

    /// <summary>May read tenant-private rows of every provider (system, admin, support).</summary>
    bool CanReadAllTenants => IsSystem || PlatformRole is PlatformRole.Admin or PlatformRole.Support;
    /// <summary>May write tenant rows of every provider (system, admin). Support is read-only.</summary>
    bool CanWriteAllTenants => IsSystem || PlatformRole is PlatformRole.Admin;

    bool HasProviderRole(Guid providerId, ProviderRole minimum) =>
        Memberships.TryGetValue(providerId, out var role) && role >= minimum;
}
