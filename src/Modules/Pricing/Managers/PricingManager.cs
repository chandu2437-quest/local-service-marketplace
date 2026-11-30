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
    PriceBreakdown Calculate(PriceRules rules, IReadOnlyDictionary<string, ScopeValue> inputs,
        IReadOnlyCollection<string> selectedAddOns, Func<string, string> fieldLabel);
    long StartingAmount(PriceRules rules, IReadOnlyList<PricingField> fields);
}

internal sealed class PricingManager(IOptions<PricingOptions> options) : IPricingManager
{
    public string Currency => options.Value.Currency;

    public void ValidateRules(PriceRules? rules, IReadOnlyList<PricingField> fields, ValidationErrors errors) =>
        PriceRulesValidator.Validate(rules, fields, Currency, errors);

    public PriceBreakdown Calculate(PriceRules rules, IReadOnlyDictionary<string, ScopeValue> inputs,
        IReadOnlyCollection<string> selectedAddOns, Func<string, string> fieldLabel) =>
        PriceCalculator.Calculate(rules, inputs, selectedAddOns, fieldLabel);

    public long StartingAmount(PriceRules rules, IReadOnlyList<PricingField> fields) =>
        PriceCalculator.StartingAmount(rules, fields);
}
