using System.Text.Json;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.Modules.Pricing.Configuration;
using Marketplace.Modules.Pricing.DataAccess;
using Marketplace.Modules.Pricing.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Errors;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Pricing.Managers;

/// <summary>
/// Freezes computed prices as quotes and reads them back. A quote records the price version
/// and the lines it was built from, so it can always be explained and never changes.
/// </summary>
public interface IQuoteManager
{
    Task<QuoteSnapshot> CreateAsync(NewQuote input, CancellationToken cancellationToken);
    /// <summary>
    /// A guest's quote is readable by whoever holds its id. A signed-in consumer's quote is
    /// readable by that consumer, the provider's members and platform staff.
    /// </summary>
    Task<QuoteSnapshot> GetAsync(Guid quoteId, CancellationToken cancellationToken);
    /// <summary>How many prices consumers saved for a provider's services since a time. A plain count; the caller decides who may know.</summary>
    Task<int> CountForProviderAsync(Guid providerId, DateTimeOffset since, CancellationToken cancellationToken);
}

internal sealed class QuoteManager(IQuoteStore store, ICurrentActor actor, IOptions<PricingOptions> options, TimeProvider clock) : IQuoteManager
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<int> CountForProviderAsync(Guid providerId, DateTimeOffset since, CancellationToken cancellationToken) =>
        store.CountForProviderAsync(providerId, since, cancellationToken);

    public async Task<QuoteSnapshot> CreateAsync(NewQuote input, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var quote = new Quote
        {
            Id = Guid.CreateVersion7(), ServiceId = input.ServiceId, ProviderId = input.ProviderId, CategoryId = input.CategoryId,
            PriceVersionId = input.PriceVersionId, PriceVersion = input.PriceVersion, ConsumerUserId = actor.UserId,
            SourceOfferId = input.SourceOfferId,
            ServiceName = input.ServiceName, ProviderName = input.ProviderName, CategoryName = input.CategoryName,
            DurationMinutes = input.DurationMinutes,
            ScopeJson = JsonSerializer.Serialize(input.Scope, Json), InputsJson = JsonSerializer.Serialize(input.Inputs, Json),
            AddOnsJson = JsonSerializer.Serialize(input.AddOns, Json), LinesJson = JsonSerializer.Serialize(input.Price.Lines, Json),
            Currency = input.Price.Currency, Subtotal = input.Price.Subtotal, MinimumApplied = input.Price.MinimumApplied,
            TaxAmount = null, Total = input.Price.Total,
            PostalCode = input.PostalCode, City = input.City, Region = input.Region,
            CreatedAtUtc = now, ExpiresAtUtc = input.ExpiresAtUtc ?? now.AddMinutes(options.Value.QuoteValidMinutes),
        };
        store.Add(quote);
        await store.SaveAsync(cancellationToken);
        return ToSnapshot(quote);
    }

    public async Task<QuoteSnapshot> GetAsync(Guid quoteId, CancellationToken cancellationToken)
    {
        var quote = await store.FindAsync(quoteId, cancellationToken);
        var mayRead = quote is not null && (quote.ConsumerUserId is null || quote.ConsumerUserId == actor.UserId
            || actor.Memberships.ContainsKey(quote.ProviderId) || actor.CanReadAllTenants);
        // "Not found" either way, so ids of other people's quotes cannot be probed.
        return mayRead ? ToSnapshot(quote!) : throw Errors.NotFound("Quote not found.");
    }

    private static QuoteSnapshot ToSnapshot(Quote q) => new(
        q.Id, q.ServiceId, q.ProviderId, q.CategoryId, q.PriceVersionId, q.PriceVersion, q.ConsumerUserId,
        q.ServiceName, q.ProviderName, q.CategoryName, q.DurationMinutes,
        JsonSerializer.Deserialize<List<QuoteScopeLine>>(q.ScopeJson, Json) ?? [],
        JsonSerializer.Deserialize<List<string>>(q.AddOnsJson, Json) ?? [],
        JsonSerializer.Deserialize<List<PriceLine>>(q.LinesJson, Json) ?? [],
        q.Currency, q.Subtotal, q.MinimumApplied, q.TaxAmount, q.Total, q.PostalCode, q.City, q.Region, q.CreatedAtUtc, q.ExpiresAtUtc)
        { SourceOfferId = q.SourceOfferId };
}
