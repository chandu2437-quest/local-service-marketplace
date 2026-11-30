using System.Text.Json;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Catalog.BusinessObjects;

/// <summary>Checks a consumer's answers against a category's input schema.</summary>
public static class ScopeRules
{
    public static IReadOnlyList<PricingField> ToPricingFields(InputSchemaDefinition schema) =>
        [.. (schema.Fields ?? []).Select(f => new PricingField(
            f.Key!,
            f.Type switch
            {
                InputFieldTypes.Integer or InputFieldTypes.Decimal => PricingFieldKind.Number,
                InputFieldTypes.Boolean => PricingFieldKind.Flag,
                InputFieldTypes.Choice => PricingFieldKind.Choice,
                _ => PricingFieldKind.Text,
            },
            f.Required, f.Min, [.. (f.Options ?? []).Select(o => o.Value!)]))];

    /// <summary>
    /// Validates and normalizes raw JSON answers. Unknown keys are rejected so a scope always
    /// means exactly what the schema says.
    /// </summary>
    public static IReadOnlyDictionary<string, ScopeValue> Normalize(
        InputSchemaDefinition schema, IReadOnlyDictionary<string, JsonElement>? inputs, ValidationErrors errors, string path = "inputs")
    {
        inputs ??= new Dictionary<string, JsonElement>();
        var fields = schema.Fields ?? [];
        var result = new Dictionary<string, ScopeValue>();

        foreach (var key in inputs.Keys.Where(key => fields.All(f => f.Key != key)))
            errors.Add($"{path}.{key}", "Unknown input for this service.");

        foreach (var field in fields)
        {
            var at = $"{path}.{field.Key}";
            if (!inputs.TryGetValue(field.Key!, out var raw) || raw.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                if (field.Required) errors.Add(at, "Required.");
                continue;
            }

            switch (field.Type)
            {
                case InputFieldTypes.Integer or InputFieldTypes.Decimal:
                    if (raw.ValueKind != JsonValueKind.Number || !raw.TryGetDecimal(out var number))
                    {
                        errors.Add(at, "Must be a number.");
                        break;
                    }
                    if (field.Type == InputFieldTypes.Integer && number != decimal.Truncate(number)) errors.Add(at, "Must be a whole number.");
                    else if (field.Min is { } min && number < min) errors.Add(at, $"Must be at least {min:0.##}.");
                    else if (field.Max is { } max && number > max) errors.Add(at, $"Must be at most {max:0.##}.");
                    else result[field.Key!] = new ScopeValue(Number: number);
                    break;

                case InputFieldTypes.Boolean:
                    if (raw.ValueKind is JsonValueKind.True or JsonValueKind.False) result[field.Key!] = new ScopeValue(Flag: raw.GetBoolean());
                    else errors.Add(at, "Must be true or false.");
                    break;

                case InputFieldTypes.Choice:
                    var choice = raw.ValueKind == JsonValueKind.String ? raw.GetString() : null;
                    if (choice is not null && (field.Options ?? []).Any(o => o.Value == choice)) result[field.Key!] = new ScopeValue(Text: choice);
                    else errors.Add(at, "Choose one of the listed options.");
                    break;

                default:
                    var text = raw.ValueKind == JsonValueKind.String ? raw.GetString() : null;
                    if (text is null) errors.Add(at, "Must be text.");
                    else if (text.Length > 1000) errors.Add(at, "Must be 1000 characters or fewer.");
                    else if (field.Required && string.IsNullOrWhiteSpace(text)) errors.Add(at, "Required.");
                    else result[field.Key!] = new ScopeValue(Text: text);
                    break;
            }
        }
        return result;
    }
}
