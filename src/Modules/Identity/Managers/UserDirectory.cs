using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.DataAccess;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Identity.Managers;

internal sealed class UserDirectory(IUserStore users) : IUserDirectory
{
    public async Task<UserSummary?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(ExternalIdentity.NormalizeEmail(email), cancellationToken);
        return user is null ? null : new UserSummary(user.Id, user.Email, user.DisplayName);
    }

    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        (await users.GetManyAsync(userIds, cancellationToken))
        .ToDictionary(u => u.Id, u => new UserSummary(u.Id, u.Email, u.DisplayName));
}
