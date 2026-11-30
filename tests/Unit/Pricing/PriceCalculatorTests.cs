using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.UnitTests.Pricing;

public sealed class PriceCalculatorTests
{
    private static readonly IReadOnlyList<PricingField> CleaningFields =
    [
        new("bedrooms", PricingFieldKind.Number, Required: true, Min: 0, []),
        new("bathrooms", PricingFieldKind.Number, Required: true, Min: 1, []),
        new("cleaningType", PricingFieldKind.Choice, Required: true, Min: null, ["standard", "deep"]),
        new("frequency", PricingFieldKind.Choice, Required: true, Min: null, ["once", "weekly"]),
        new("pets", PricingFieldKind.Flag, Required: false, Min: null, []),
    ];

    /// <summary>The blueprint's example: $65 base + $10 per bedroom + $15 per bathroom, oven add-on $25.</summary>
    private static readonly PriceRules StandardClean = new("USD", 6500, null,
        [
            new("bedrooms", AdjustmentKinds.PerUnit, Amount: 1000),
            new("bathrooms", AdjustmentKinds.PerUnit, Amount: 1500),
            new("cleaningType", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["deep"] = 4500 }),
            new("frequency", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["weekly"] = -1000 }),
            new("pets", AdjustmentKinds.Flag, Amount: 1500),
        ],
        [new("oven", "Inside oven", 2500), new("fridge", "Inside fridge", 2000)]);

    private static Dictionary<string, ScopeValue> Scope(int beds, int baths, string type = "standard", string frequency = "once", bool pets = false) => new()
    {
        ["bedrooms"] = new(Number: beds),
        ["bathrooms"] = new(Number: baths),
        ["cleaningType"] = new(Text: type),
        ["frequency"] = new(Text: frequency),
        ["pets"] = new(Flag: pets),
    };

    private static PriceBreakdown Price(PriceRules rules, Dictionary<string, ScopeValue> scope, params string[] addOns) =>
        PriceCalculator.Calculate(rules, scope, addOns, key => key);

    [Fact]
    public void Blueprint_example_two_bed_two_bath_standard_clean_is_115_dollars()
    {
        var price = Price(StandardClean, Scope(2, 2));
        Assert.Equal(11500, price.Total);
        Assert.Equal("USD", price.Currency);
        Assert.Equal([6500, 2000, 3000], price.Lines.Select(l => l.Amount));
    }

    [Fact]
    public void Blueprint_example_with_oven_add_on_is_140_dollars() =>
        Assert.Equal(14000, Price(StandardClean, Scope(2, 2), "oven").Total);

    [Fact]
    public void Options_flags_and_discounts_are_applied_and_explained()
    {
        var price = Price(StandardClean, Scope(3, 2, "deep", "weekly", pets: true), "oven", "fridge");
        // 65 + 30 + 30 + 45 - 10 + 15 + 25 + 20
        Assert.Equal(22000, price.Total);
        Assert.Contains(price.Lines, l => l is { Code: "input:frequency", Amount: -1000 });
        Assert.Contains(price.Lines, l => l is { Code: "addOn:fridge", Label: "Inside fridge" });
        Assert.Equal(price.Total, price.Lines.Sum(l => l.Amount));
    }

    [Fact]
    public void Unselected_and_unknown_add_ons_cost_nothing() =>
        Assert.Equal(11500, Price(StandardClean, Scope(2, 2), "garage").Total);

    [Fact]
    public void Minimum_charge_applies_when_the_subtotal_is_lower()
    {
        var hourly = new PriceRules("USD", 0, 12000, [new("hours", AdjustmentKinds.PerUnit, Amount: 5000)]);
        var oneHour = Price(hourly, new() { ["hours"] = new(Number: 1) });
        Assert.Equal(5000, oneHour.Subtotal);
        Assert.True(oneHour.MinimumApplied);
        Assert.Equal(12000, oneHour.Total);

        var threeHours = Price(hourly, new() { ["hours"] = new(Number: 3) });
        Assert.False(threeHours.MinimumApplied);
        Assert.Equal(15000, threeHours.Total);
    }

    [Fact]
    public void Included_units_are_not_charged_and_fractions_round_to_the_cent()
    {
        var rules = new PriceRules("USD", 10000, null, [new("hours", AdjustmentKinds.PerUnit, Amount: 3333, IncludedUnits: 2)]);
        Assert.Equal(10000, Price(rules, new() { ["hours"] = new(Number: 1) }).Total);
        Assert.Equal(10000 + 1667, Price(rules, new() { ["hours"] = new(Number: 2.5m) }).Total); // 0.5 x 33.33 = 16.665 -> 16.67
    }

    [Fact]
    public void A_discount_never_makes_the_price_negative()
    {
        var rules = new PriceRules("USD", 500, null,
            [new("frequency", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["weekly"] = -5000 })]);
        Assert.Equal(0, Price(rules, new() { ["frequency"] = new(Text: "weekly") }).Total);
    }

    [Fact]
    public void Starting_amount_is_the_cheapest_valid_scope()
    {
        // 0 bedrooms, 1 bathroom, standard, weekly discount: 65 + 0 + 15 + 0 - 10
        Assert.Equal(7000, PriceCalculator.StartingAmount(StandardClean, CleaningFields));
        Assert.Equal(9000, PriceCalculator.StartingAmount(StandardClean with { MinimumAmount = 9000 }, CleaningFields));
    }

    [Fact]
    public void Valid_rules_pass_validation()
    {
        var errors = new ValidationErrors();
        PriceRulesValidator.Validate(StandardClean, CleaningFields, "USD", errors);
        Assert.False(errors.Any);
    }

    [Fact]
    public void Rules_must_match_the_category_fields_and_currency()
    {
        var rules = new PriceRules("EUR", -1, null,
            [
                new("garage", AdjustmentKinds.PerUnit, Amount: 100),             // unknown field
                new("cleaningType", AdjustmentKinds.PerUnit, Amount: 100),       // wrong kind for a choice
                new("frequency", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["daily"] = 1 }),
                new("bedrooms", AdjustmentKinds.PerUnit),                        // missing amount
                new("bedrooms", AdjustmentKinds.PerUnit, Amount: 1),             // duplicate
                new("pets", "surcharge", Amount: 1),                             // unknown kind
            ],
            [new("oven", "Oven", 100), new("oven", "", 100)]);
        var errors = new ValidationErrors();
        PriceRulesValidator.Validate(rules, CleaningFields, "USD", errors);

        var keys = errors.ToDictionary().Keys;
        Assert.Superset(new HashSet<string>
        {
            "priceRules.currency", "priceRules.baseAmount", "priceRules.adjustments[0].field",
            "priceRules.adjustments[1].kind", "priceRules.adjustments[2].optionAmounts.daily",
            "priceRules.adjustments[3].amount", "priceRules.adjustments[4].field", "priceRules.adjustments[5].kind",
            "priceRules.addOns[1].key", "priceRules.addOns[1].label",
        }, keys.ToHashSet());
    }

    [Fact]
    public void Rules_round_trip_through_json()
    {
        var restored = PriceRules.FromJson(StandardClean.ToJson());
        Assert.Equal(11500, Price(restored, Scope(2, 2)).Total);
    }
}
