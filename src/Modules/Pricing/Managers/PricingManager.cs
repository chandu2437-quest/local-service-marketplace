using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.Modules.Pricing.Configuration;
using Marketplace.SharedKernel.Errors;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Pricing.Managers;

/// <summary>
/// The one pricing engine. The provider's price preview, the storefront and (from Sprint 3)
/// quotes and checkout all go through it, so they can never disagree.
/// </summary>
public interface IPricingManager
{
    string Currency { get; }
    void ValidateRules(PriceRules? rules, IReadOnlyList<PricingField> fields, ValidationErrors errors);
    /// <param name="discount">A deal in force for the service, if any.</param>
    PriceBreakdown Calculate(PriceRules rules, IReadOnlyDictionary<string, ScopeValue> inputs,
        IReadOnlyCollection<string> selectedAddOns, Func<string, string> fieldLabel, PriceDiscount? discount = null);
    long StartingAmount(PriceRules rules, IReadOnlyList<PricingField> fields, PriceDiscount? discount = null);
    /// <summary>
    /// A price a provider stated themselves (an offer on a customer request), as a breakdown
    /// with one line. Reports an amount that cannot be charged on <paramref name="field"/>.
    /// </summary>
    PriceBreakdown Stated(long amount, string label, string field, ValidationErrors errors);
}

internal sealed class PricingManager(IOptions<PricingOptions> options) : IPricingManager
{
    public string Currency => options.Value.Currency;

    public void ValidateRules(PriceRules? rules, IReadOnlyList<PricingField> fields, ValidationErrors errors) =>
        PriceRulesValidator.Validate(rules, fields, Currency, errors);

    public PriceBreakdown Calculate(PriceRules rules, IReadOnlyDictionary<string, ScopeValue> inputs,
        IReadOnlyCollection<string> selectedAddOns, Func<string, string> fieldLabel, PriceDiscount? discount = null) =>
        PriceCalculator.Calculate(rules, inputs, selectedAddOns, fieldLabel, discount);

    public long StartingAmount(PriceRules rules, IReadOnlyList<PricingField> fields, PriceDiscount? discount = null) =>
        PriceCalculator.StartingAmount(rules, fields, discount);

    public PriceBreakdown Stated(long amount, string label, string field, ValidationErrors errors)
    {
        if (amount is <= 0 or > PriceRulesValidator.MaxAmount) errors.Add(field, "Enter a price above zero.");
        return new PriceBreakdown(Currency, [new PriceLine(StatedPriceLine, label, amount)], amount, MinimumApplied: false, amount);
    }

    public const string StatedPriceLine = "offer";
}
