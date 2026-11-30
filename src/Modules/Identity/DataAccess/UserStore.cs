using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Identity.DataAccess;

public interface IUserStore
{
    Task<User?> FindBySubjectAsync(string subject, CancellationToken cancellationToken);
    Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<User?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<UserAccount>> ListAsync(string? search, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<User>> ListByEmailSuffixAsync(string suffix, CancellationToken cancellationToken);
    void Add(User user);
    void Detach(User user);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class UserStore(IMarketplaceDb db) : IUserStore
{
    private DbSet<User> Users => db.Set<User>();

    public Task<User?> FindBySubjectAsync(string subject, CancellationToken cancellationToken) =>
        Users.FirstOrDefaultAsync(u => u.IdentitySubject == subject, cancellationToken);

    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

    public Task<User?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserAccount>> ListAsync(string? search, int limit, CancellationToken cancellationToken)
    {
        var query = Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u => u.Email.Contains(term) || u.DisplayName.Contains(term));
        }
        return await query.OrderBy(u => u.Email).Take(limit)
            .Select(u => new UserAccount(u.Id, u.Email, u.DisplayName, u.PlatformRole, u.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<User>> ListByEmailSuffixAsync(string suffix, CancellationToken cancellationToken) =>
        await Users.AsNoTracking().Where(u => u.Email.EndsWith(suffix))
            .OrderBy(u => u.DisplayName).ToListAsync(cancellationToken);

    public void Add(User user) => Users.Add(user);

    public void Detach(User user) => Users.Entry(user).State = EntityState.Detached;

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
