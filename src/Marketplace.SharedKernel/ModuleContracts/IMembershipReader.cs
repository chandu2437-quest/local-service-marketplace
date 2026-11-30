using Marketplace.SharedKernel.Auth;

namespace Marketplace.SharedKernel.ModuleContracts;

/// <summary>Implemented by the Providers module; used by Identity to build the current actor.</summary>
public interface IMembershipReader
{
    Task<IReadOnlyDictionary<Guid, ProviderRole>> GetForUserAsync(Guid userId, CancellationToken cancellationToken);
}
