namespace Marketplace.SharedKernel.ModuleContracts;

public sealed record UserSummary(Guid Id, string Email, string DisplayName);

/// <summary>Implemented by the Identity module; lets other modules look users up.</summary>
public interface IUserDirectory
{
    Task<UserSummary?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
