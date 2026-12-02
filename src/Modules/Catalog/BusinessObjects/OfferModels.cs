using Marketplace.Modules.Pricing.BusinessObjects;

namespace Marketplace.Modules.Catalog.BusinessObjects;

/// <summary>Whether a service can be priced for the scope a consumer asked about.</summary>
public enum OfferPricing
{
    /// <summary>An exact price was computed for the scope.</summary>
    Priced = 0,
    /// <summary>The provider prices this service by quote.</summary>
    QuoteRequired = 1,
    /// <summary>The service was written for an older version of the category's questions, so the same scope cannot be priced.</summary>
    ScopeDiffers = 2,
}

/// <summary>One answer of a scope, with the words a person sees.</summary>
public sealed record ScopeAnswer(string Key, string Label, string Value, string DisplayValue);

/// <summary>The category and the answers every offer in a result was priced for.</summary>
public sealed record OfferScope(Guid CategoryId, string CategorySlug, string CategoryName, int SchemaVersion, IReadOnlyList<ScopeAnswer> Answers)
{
    /// <summary>The validated answers as stored in a quote: key to number, true/false or text.</summary>
    public IReadOnlyDictionary<string, object> Values { get; init; } = new Dictionary<string, object>();
}

/// <summary>A published service priced (or not) for one scope.</summary>
public sealed record ServiceOffer(
    Guid ServiceId, Guid ProviderId, string Name, string Description, int DurationMinutes, OfferPricing Pricing,
    PriceBreakdown? Price, Guid? PriceVersionId, int PriceVersion, IReadOnlyList<PublicAddOn> AddOns, IReadOnlyList<string> SelectedAddOns);

public sealed record ScopedOffers(OfferScope Scope, IReadOnlyList<ServiceOffer> Offers);

public static class OfferRules
{
    /// <summary>Describes validated answers in schema order, for display and for the quote snapshot.</summary>
    public static IReadOnlyList<ScopeAnswer> Describe(InputSchemaDefinition schema, IReadOnlyDictionary<string, ScopeValue> values) =>
        [.. (schema.Fields ?? []).Where(f => values.ContainsKey(f.Key!)).Select(field =>
        {
            var value = values[field.Key!];
            var (raw, display) = value switch
            {
                { Number: { } number } => (number.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
                    number.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)),
                { Flag: { } flag } => (flag ? "true" : "false", flag ? "Yes" : "No"),
                _ => (value.Text ?? "", (field.Options ?? []).FirstOrDefault(o => o.Value == value.Text)?.Label ?? value.Text ?? ""),
            };
            return new ScopeAnswer(field.Key!, field.Label!, raw, display);
        })];

    public static IReadOnlyDictionary<string, object> ToValues(IReadOnlyDictionary<string, ScopeValue> values) =>
        values.ToDictionary(v => v.Key, v => v.Value switch
        {
            { Number: { } number } => (object)number,
            { Flag: { } flag } => flag,
            var other => other.Text ?? "",
        });
}
