using System.Text.Json;
using System.Text.RegularExpressions;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Catalog.BusinessObjects;

/// <summary>
/// The inputs a consumer provides to scope a service in one category (bedrooms, vehicle
/// type, ...). Stored as JSON per schema version, so new categories need no code change.
/// </summary>
public sealed record InputSchemaDefinition(IReadOnlyList<InputFieldDefinition>? Fields)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static InputSchemaDefinition Empty { get; } = new([]);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static InputSchemaDefinition FromJson(string json) =>
        JsonSerializer.Deserialize<InputSchemaDefinition>(json, Json) ?? Empty;
}

public sealed record InputFieldDefinition(
    string? Key, string? Label, string? Type, bool Required = false,
    decimal? Min = null, decimal? Max = null, IReadOnlyList<InputOption>? Options = null, string? HelpText = null);

public sealed record InputOption(string? Value, string? Label);

public static class InputFieldTypes
{
    public const string Integer = "integer";
    public const string Decimal = "decimal";
    public const string Boolean = "boolean";
    public const string Choice = "choice";
    public const string Text = "text";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Integer, Decimal, Boolean, Choice, Text };
}

public static partial class InputSchemaRules
{
    public const int MaxFields = 30;
    public const int MaxOptions = 50;

    [GeneratedRegex("^[a-z][a-zA-Z0-9]{0,39}$")]
    private static partial Regex KeyPattern();

    /// <summary>Adds an error for every problem that would make the schema unusable.</summary>
    public static void Validate(InputSchemaDefinition? schema, ValidationErrors errors, string path = "inputSchema")
    {
        if (schema?.Fields is null)
        {
            errors.Add(path, "Provide a fields array (it may be empty).");
            return;
        }
        if (schema.Fields.Count > MaxFields) errors.Add($"{path}.fields", $"At most {MaxFields} fields.");

        var seen = new HashSet<string>();
        for (var i = 0; i < schema.Fields.Count; i++)
        {
            var field = schema.Fields[i];
            var at = $"{path}.fields[{i}]";

            if (field.Key is null || !KeyPattern().IsMatch(field.Key))
                errors.Add($"{at}.key", "Use camelCase letters and digits, starting with a lower-case letter (max 40).");
            else if (!seen.Add(field.Key))
                errors.Add($"{at}.key", $"Duplicate key '{field.Key}'.");

            errors.Required($"{at}.label", field.Label, 100);

            if (field.Type is null || !InputFieldTypes.All.Contains(field.Type))
            {
                errors.Add($"{at}.type", $"Must be one of: {string.Join(", ", InputFieldTypes.All.Order())}.");
                continue;
            }

            var numeric = field.Type is InputFieldTypes.Integer or InputFieldTypes.Decimal;
            if (!numeric && (field.Min is not null || field.Max is not null))
                errors.Add($"{at}.min", "min and max apply to numeric fields only.");
            if (numeric && field.Min > field.Max) errors.Add($"{at}.min", "min must not exceed max.");

            if (field.Type == InputFieldTypes.Choice)
                ValidateOptions(field, errors, at);
            else if (field.Options is { Count: > 0 })
                errors.Add($"{at}.options", "options apply to choice fields only.");
        }
    }

    private static void ValidateOptions(InputFieldDefinition field, ValidationErrors errors, string at)
    {
        if (field.Options is not { Count: > 0 })
        {
            errors.Add($"{at}.options", "A choice field needs at least one option.");
            return;
        }
        if (field.Options.Count > MaxOptions) errors.Add($"{at}.options", $"At most {MaxOptions} options.");

        var values = new HashSet<string>();
        for (var j = 0; j < field.Options.Count; j++)
        {
            var option = field.Options[j];
            errors.Required($"{at}.options[{j}].label", option.Label, 100);
            if (string.IsNullOrWhiteSpace(option.Value) || option.Value.Length > 40)
                errors.Add($"{at}.options[{j}].value", "Required, max 40 characters.");
            else if (!values.Add(option.Value))
                errors.Add($"{at}.options[{j}].value", $"Duplicate value '{option.Value}'.");
        }
    }
}
