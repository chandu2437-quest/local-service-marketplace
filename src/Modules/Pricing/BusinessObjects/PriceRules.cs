using System.Text.Json;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Pricing.BusinessObjects;

/// <summary>
/// A provider's price for one service, as data. One evaluator covers every pricing model
/// that can be computed up front (fixed, calculated, hourly), so a new category or model
/// needs no pricing code. All amounts are integer minor units (cents).
/// Evaluation order: base, adjustments in listed order, add-ons, a deal's discount, then the minimum.
/// </summary>
public sealed record PriceRules(
    string? Currency, long BaseAmount, long? MinimumAmount = null,
    IReadOnlyList<PriceAdjustment>? Adjustments = null, IReadOnlyList<PriceAddOn>? AddOns = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static PriceRules FromJson(string json) =>
        JsonSerializer.Deserialize<PriceRules>(json, Json) ?? throw new InvalidOperationException("Empty price rules.");
}

/// <summary>How one scope input changes the price.</summary>
/// <param name="Field">Key of a field in the category's input schema.</param>
/// <param name="Kind">One of <see cref="AdjustmentKinds"/>.</param>
/// <param name="Amount">perUnit: price per unit. flag: price when the answer is yes.</param>
/// <param name="IncludedUnits">perUnit only: units already covered by the base price.</param>
/// <param name="OptionAmounts">option only: price per choice; unlisted choices cost nothing. May be negative (a discount).</param>
public sealed record PriceAdjustment(
    string? Field, string? Kind, long? Amount = null, decimal? IncludedUnits = null,
    IReadOnlyDictionary<string, long>? OptionAmounts = null);

/// <summary>An optional extra the consumer can add, for example "inside oven".</summary>
public sealed record PriceAddOn(string? Key, string? Label, long Amount);

public static class AdjustmentKinds
{
    public const string PerUnit = "perUnit";
    public const string Option = "option";
    public const string Flag = "flag";
}

/// <summary>What pricing needs to know about a scope input, independent of the catalog.</summary>
public sealed record PricingField(string Key, PricingFieldKind Kind, bool Required, decimal? Min, IReadOnlyList<string> OptionValues);

public enum PricingFieldKind { Number, Flag, Choice, Text }

/// <summary>A validated answer to one scope input.</summary>
public readonly record struct ScopeValue(decimal? Number = null, bool? Flag = null, string? Text = null);

public sealed record PriceLine(string Code, string Label, long Amount);

/// <summary>A deal's discount: a percentage off everything before it. The provider's minimum price still applies afterwards.</summary>
public sealed record PriceDiscount(string Label, int PercentOff);

/// <summary>A computed price with the lines that explain it.</summary>
public sealed record PriceBreakdown(string Currency, IReadOnlyList<PriceLine> Lines, long Subtotal, bool MinimumApplied, long Total);

public static class PriceRulesValidator
{
    public const long MaxAmount = 100_000_00; // 100,000.00 in minor units
    public const int MaxAddOns = 30;

    public static void Validate(PriceRules? rules, IReadOnlyList<PricingField> fields, string currency,
        ValidationErrors errors, string path = "priceRules")
    {
        if (rules is null)
        {
            errors.Add(path, "Price rules are required for this pricing model.");
            return;
        }
        if (rules.Currency != currency) errors.Add($"{path}.currency", $"Must be {currency}.");
        Amount(rules.BaseAmount, $"{path}.baseAmount", errors);
        if (rules.MinimumAmount is { } minimum) Amount(minimum, $"{path}.minimumAmount", errors);

        var byKey = fields.ToDictionary(f => f.Key);
        var used = new HashSet<string>();
        var adjustments = rules.Adjustments ?? [];
        for (var i = 0; i < adjustments.Count; i++)
        {
            var adjustment = adjustments[i];
            var at = $"{path}.adjustments[{i}]";
            if (adjustment.Field is null || !byKey.TryGetValue(adjustment.Field, out var field))
            {
                errors.Add($"{at}.field", "Unknown input field for this category.");
                continue;
            }
            if (!used.Add(field.Key)) errors.Add($"{at}.field", $"'{field.Key}' already has a price adjustment.");

            switch (adjustment.Kind)
            {
                case AdjustmentKinds.PerUnit:
                    if (field.Kind != PricingFieldKind.Number) errors.Add($"{at}.kind", "perUnit needs a numeric field.");
                    RequiredAmount(adjustment.Amount, $"{at}.amount", errors);
                    if (adjustment.IncludedUnits is < 0) errors.Add($"{at}.includedUnits", "Must be zero or more.");
                    break;
                case AdjustmentKinds.Flag:
                    if (field.Kind != PricingFieldKind.Flag) errors.Add($"{at}.kind", "flag needs a yes/no field.");
                    RequiredAmount(adjustment.Amount, $"{at}.amount", errors);
                    break;
                case AdjustmentKinds.Option:
                    if (field.Kind != PricingFieldKind.Choice) errors.Add($"{at}.kind", "option needs a choice field.");
                    foreach (var (option, amount) in adjustment.OptionAmounts ?? new Dictionary<string, long>())
                    {
                        if (!field.OptionValues.Contains(option)) errors.Add($"{at}.optionAmounts.{option}", "Unknown choice.");
                        if (amount is < -MaxAmount or > MaxAmount) errors.Add($"{at}.optionAmounts.{option}", "Amount is out of range.");
                    }
                    break;
                default:
                    errors.Add($"{at}.kind", "Must be perUnit, option or flag.");
                    break;
            }
        }

        var addOns = rules.AddOns ?? [];
        if (addOns.Count > MaxAddOns) errors.Add($"{path}.addOns", $"At most {MaxAddOns} add-ons.");
        var keys = new HashSet<string>();
        for (var i = 0; i < addOns.Count; i++)
        {
            var at = $"{path}.addOns[{i}]";
            if (string.IsNullOrWhiteSpace(addOns[i].Key) || addOns[i].Key!.Length > 40) errors.Add($"{at}.key", "Required, max 40 characters.");
            else if (!keys.Add(addOns[i].Key!)) errors.Add($"{at}.key", "Duplicate add-on.");
            errors.Required($"{at}.label", addOns[i].Label, 100);
            Amount(addOns[i].Amount, $"{at}.amount", errors);
        }
    }

    private static void RequiredAmount(long? amount, string field, ValidationErrors errors)
    {
        if (amount is null) errors.Add(field, "Required.");
        else Amount(amount.Value, field, errors);
    }

    private static void Amount(long amount, string field, ValidationErrors errors)
    {
        if (amount is < 0 or > MaxAmount) errors.Add(field, "Must be between 0 and 100,000.00.");
    }
}

public static class PriceCalculator
{
    /// <summary>Code of the price line a deal adds.</summary>
    public const string DealLine = "deal";

    /// <summary>Prices a scope. Inputs must already be validated against the category schema.</summary>
    public static PriceBreakdown Calculate(PriceRules rules, IReadOnlyDictionary<string, ScopeValue> inputs,
        IReadOnlyCollection<string> selectedAddOns, Func<string, string> fieldLabel, PriceDiscount? discount = null)
    {
        var lines = new List<PriceLine> { new("base", "Base price", rules.BaseAmount) };

        foreach (var adjustment in rules.Adjustments ?? [])
        {
            if (adjustment.Field is null || !inputs.TryGetValue(adjustment.Field, out var value)) continue;
            var amount = adjustment.Kind switch
            {
                AdjustmentKinds.PerUnit when value.Number is { } units =>
                    RoundToMinorUnits(Math.Max(0, units - (adjustment.IncludedUnits ?? 0)) * (adjustment.Amount ?? 0)),
                AdjustmentKinds.Flag when value.Flag == true => adjustment.Amount ?? 0,
                AdjustmentKinds.Option when value.Text is { } option =>
                    adjustment.OptionAmounts?.GetValueOrDefault(option) ?? 0,
                _ => 0,
            };
            if (amount != 0) lines.Add(new($"input:{adjustment.Field}", fieldLabel(adjustment.Field), amount));
        }

        foreach (var addOn in rules.AddOns ?? [])
            if (addOn.Key is not null && selectedAddOns.Contains(addOn.Key))
                lines.Add(new($"addOn:{addOn.Key}", addOn.Label ?? addOn.Key, addOn.Amount));

        if (discount is { PercentOff: > 0 })
        {
            var off = RoundToMinorUnits(Math.Max(0, lines.Sum(line => line.Amount)) * Math.Min(discount.PercentOff, 100) / 100m);
            if (off > 0) lines.Add(new(DealLine, discount.Label, -off));
        }

        var subtotal = Math.Max(0, lines.Sum(line => line.Amount));
        var minimum = rules.MinimumAmount ?? 0;
        return new PriceBreakdown(rules.Currency!, lines, subtotal, subtotal < minimum, Math.Max(subtotal, minimum));
    }

    /// <summary>The lowest price any valid scope can produce, for "from $X" labels.</summary>
    public static long StartingAmount(PriceRules rules, IReadOnlyList<PricingField> fields, PriceDiscount? discount = null)
    {
        var byKey = fields.ToDictionary(f => f.Key);
        var total = rules.BaseAmount;
        foreach (var adjustment in rules.Adjustments ?? [])
        {
            if (adjustment.Field is null || !byKey.TryGetValue(adjustment.Field, out var field)) continue;
            total += adjustment.Kind switch
            {
                AdjustmentKinds.PerUnit =>
                    RoundToMinorUnits(Math.Max(0, (field.Min ?? 0) - (adjustment.IncludedUnits ?? 0)) * (adjustment.Amount ?? 0)),
                AdjustmentKinds.Option => LowestOption(adjustment, field),
                _ => 0,
            };
        }
        total = Math.Max(0, total);
        if (discount is { PercentOff: > 0 }) total -= RoundToMinorUnits(total * Math.Min(discount.PercentOff, 100) / 100m);
        return Math.Max(total, rules.MinimumAmount ?? 0);
    }

    private static long LowestOption(PriceAdjustment adjustment, PricingField field)
    {
        var amounts = field.OptionValues.Select(option => adjustment.OptionAmounts?.GetValueOrDefault(option) ?? 0).ToList();
        if (amounts.Count == 0) return 0;
        return field.Required ? amounts.Min() : Math.Min(0, amounts.Min());
    }

    private static long RoundToMinorUnits(decimal amount) => (long)Math.Round(amount, MidpointRounding.AwayFromZero);
}
