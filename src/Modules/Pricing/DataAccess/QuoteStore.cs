using Marketplace.Modules.Pricing.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Pricing.DataAccess;

public interface IQuoteStore
{
    Task<Quote?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<int> CountForProviderAsync(Guid providerId, DateTimeOffset since, CancellationToken cancellationToken);
    void Add(Quote quote);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class QuoteStore(IMarketplaceDb db) : IQuoteStore
{
    public Task<Quote?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Quote>().AsNoTracking().FirstOrDefaultAsync(q => q.Id == id, cancellationToken);

    public Task<int> CountForProviderAsync(Guid providerId, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Set<Quote>().CountAsync(q => q.ProviderId == providerId && q.CreatedAtUtc >= since, cancellationToken);

    public void Add(Quote quote) => db.Set<Quote>().Add(quote);

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
