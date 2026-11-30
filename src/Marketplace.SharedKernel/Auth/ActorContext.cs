namespace Marketplace.SharedKernel.Auth;

/// <summary>
/// Scoped holder behind <see cref="ICurrentActor"/>. Starts as an anonymous guest; the
/// identity middleware signs the caller in, and trusted background work becomes system.
/// </summary>
public sealed class ActorContext : ICurrentActor
{
    private readonly Dictionary<Guid, ProviderRole> _memberships = [];

    public bool IsAuthenticated => UserId is not null;
    public Guid? UserId { get; private set; }
    public PlatformRole PlatformRole { get; private set; }
    public bool HasMfa { get; private set; }
    public bool IsSystem { get; private set; }
    public IReadOnlyDictionary<Guid, ProviderRole> Memberships => _memberships;

    public void SignIn(Guid userId, PlatformRole platformRole, bool hasMfa,
        IReadOnlyDictionary<Guid, ProviderRole> memberships)
    {
        UserId = userId;
        PlatformRole = platformRole;
        HasMfa = hasMfa;
        IsSystem = false;
        _memberships.Clear();
        foreach (var (providerId, role) in memberships) _memberships[providerId] = role;
    }

    /// <summary>For migrations, seeding and background jobs only. Never call from a request.</summary>
    public void BecomeSystem()
    {
        UserId = null;
        PlatformRole = PlatformRole.None;
        IsSystem = true;
        _memberships.Clear();
    }

    /// <summary>Reflects a membership created during this unit of work.</summary>
    public void GrantMembership(Guid providerId, ProviderRole role) => _memberships[providerId] = role;
}
