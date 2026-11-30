namespace Marketplace.SharedKernel.Data;

/// <summary>The tenant itself (a provider). Updates and deletes require membership.</summary>
public interface ITenantRoot
{
    Guid Id { get; }
}

/// <summary>
/// A row owned by one provider (tenant). Writes are rejected by the database context unless
/// the current actor belongs to that provider (or is system/admin). Reads are unrestricted,
/// so use this for data that is public once published (for example a service area).
/// </summary>
public interface ITenantScoped
{
    Guid ProviderId { get; }
}

/// <summary>
/// A tenant row that is also private: a global query filter hides it from every actor
/// outside the provider. Trusted lookups must opt out explicitly with
/// <c>IgnoreQueryFilters()</c> and apply their own predicate.
/// </summary>
public interface ITenantPrivate : ITenantScoped;

/// <summary>Thrown when a unit of work tries to write another tenant's data.</summary>
public sealed class TenantIsolationException(string entity, Guid providerId)
    : Exception($"Actor may not write {entity} for provider {providerId}.")
{
    public string Entity { get; } = entity;
    public Guid ProviderId { get; } = providerId;
}
