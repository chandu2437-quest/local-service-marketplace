using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.UnitTests.Catalog;

public sealed class InputSchemaRulesTests
{
    private static IReadOnlyDictionary<string, string[]> Validate(InputSchemaDefinition? schema)
    {
        var errors = new ValidationErrors();
        InputSchemaRules.Validate(schema, errors);
        return errors.ToDictionary();
    }

    [Fact]
    public void Valid_schema_with_every_field_type_passes()
    {
        var schema = new InputSchemaDefinition(
        [
            new("bedrooms", "Bedrooms", InputFieldTypes.Integer, Required: true, Min: 0, Max: 10),
            new("hours", "Hours", InputFieldTypes.Decimal, Min: 0.5m, Max: 12),
            new("pets", "Pets at home", InputFieldTypes.Boolean),
            new("notes", "Notes", InputFieldTypes.Text),
            new("frequency", "How often", InputFieldTypes.Choice, Options: [new("once", "One time"), new("weekly", "Weekly")]),
        ]);
        Assert.Empty(Validate(schema));
    }

    [Fact]
    public void Empty_schema_is_allowed() => Assert.Empty(Validate(InputSchemaDefinition.Empty));

    [Fact]
    public void Missing_fields_array_is_rejected() => Assert.Contains("inputSchema", Validate(new InputSchemaDefinition(null)).Keys);

    [Theory]
    [InlineData("Bedrooms")]
    [InlineData("bed rooms")]
    [InlineData("1bed")]
    [InlineData("")]
    [InlineData(null)]
    public void Keys_must_be_camel_case(string? key) =>
        Assert.Contains("inputSchema.fields[0].key", Validate(new([new(key, "Label", InputFieldTypes.Text)])).Keys);

    [Fact]
    public void Duplicate_keys_are_rejected()
    {
        var errors = Validate(new([new("size", "Size", InputFieldTypes.Text), new("size", "Size again", InputFieldTypes.Text)]));
        Assert.Contains("inputSchema.fields[1].key", errors.Keys);
    }

    [Fact]
    public void Unknown_type_is_rejected() =>
        Assert.Contains("inputSchema.fields[0].type", Validate(new([new("size", "Size", "colour")])).Keys);

    [Fact]
    public void Choice_requires_unique_options()
    {
        Assert.Contains("inputSchema.fields[0].options", Validate(new([new("kind", "Kind", InputFieldTypes.Choice)])).Keys);
        var duplicate = Validate(new([new("kind", "Kind", InputFieldTypes.Choice, Options: [new("a", "A"), new("a", "B")])]));
        Assert.Contains("inputSchema.fields[0].options[1].value", duplicate.Keys);
    }

    [Fact]
    public void Range_only_applies_to_numbers_and_must_be_ordered()
    {
        Assert.Contains("inputSchema.fields[0].min", Validate(new([new("n", "N", InputFieldTypes.Integer, Min: 5, Max: 1)])).Keys);
        Assert.Contains("inputSchema.fields[0].min", Validate(new([new("t", "T", InputFieldTypes.Text, Min: 1)])).Keys);
    }

    [Fact]
    public void Schema_round_trips_through_json()
    {
        var schema = new InputSchemaDefinition([new("kind", "Kind", InputFieldTypes.Choice, Required: true, Options: [new("a", "A")])]);
        var restored = InputSchemaDefinition.FromJson(schema.ToJson());
        var field = Assert.Single(restored.Fields!);
        Assert.Equal("kind", field.Key);
        Assert.True(field.Required);
        Assert.Equal("a", Assert.Single(field.Options!).Value);
    }
}
