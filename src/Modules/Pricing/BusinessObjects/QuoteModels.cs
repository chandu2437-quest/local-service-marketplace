namespace Marketplace.Modules.Pricing.BusinessObjects;

/// <summary>One answer of the quoted scope, with the words a person sees.</summary>
public sealed record QuoteScopeLine(string Key, string Label, string Value, string DisplayValue);

/// <summary>Everything needed to freeze a price. The caller has already validated the scope and priced it with the pricing engine.</summary>
public sealed record NewQuote(
    Guid ServiceId, Guid ProviderId, Guid CategoryId, Guid PriceVersionId, int PriceVersion,
    string ServiceName, string ProviderName, string CategoryName, int DurationMinutes,
    IReadOnlyList<QuoteScopeLine> Scope, IReadOnlyDictionary<string, object> Inputs, IReadOnlyList<string> AddOns,
    PriceBreakdown Price, string PostalCode, string City, string Region);

/// <summary>A frozen price as callers see it.</summary>
public sealed record QuoteSnapshot(
    Guid Id, Guid ServiceId, Guid ProviderId, Guid CategoryId, Guid PriceVersionId, int PriceVersion, Guid? ConsumerUserId,
    string ServiceName, string ProviderName, string CategoryName, int DurationMinutes,
    IReadOnlyList<QuoteScopeLine> Scope, IReadOnlyList<string> AddOns, IReadOnlyList<PriceLine> Lines,
    string Currency, long Subtotal, bool MinimumApplied, long? TaxAmount, long Total,
    string PostalCode, string City, string Region, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc)
{
    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAtUtc;
}
