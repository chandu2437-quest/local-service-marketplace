using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Catalog.Seeding;

internal sealed class CatalogSeeder(IMarketplaceDb db, TimeProvider clock) : ISeedContributor
{
    public int Order => 30;

    public async Task SeedReferenceDataAsync(CancellationToken cancellationToken)
    {
        PricingModel[] models =
        [
            new() { Key = "fixed", Name = "Fixed / unit", SortOrder = 10, Description = "A set price per package or unit, plus add-ons." },
            new() { Key = "calculated", Name = "Calculated", SortOrder = 20, Description = "Price computed from the consumer's inputs." },
            new() { Key = "hourly", Name = "Hourly", SortOrder = 30, Description = "Rate per hour with a minimum." },
            new() { Key = "quote", Name = "Quote", SortOrder = 40, RequiresQuote = true, Description = "The provider reviews the job and sends a binding quote." },
            new() { Key = "subscription", Name = "Subscription / usage", SortOrder = 50, RequiresQuote = true, Description = "Recurring plans from external partners." },
        ];
        var existing = await db.Set<PricingModel>().Select(m => m.Key).ToListAsync(cancellationToken);
        db.Set<PricingModel>().AddRange(models.Where(m => !existing.Contains(m.Key)));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The pilot's two launch categories plus coming-soon placeholders.</summary>
    public async Task SeedDemoDataAsync(CancellationToken cancellationToken)
    {
        var cleaning = new InputSchemaDefinition(
        [
            new("bedrooms", "Bedrooms", InputFieldTypes.Integer, Required: true, Min: 0, Max: 10),
            new("bathrooms", "Bathrooms", InputFieldTypes.Integer, Required: true, Min: 1, Max: 10),
            new("cleaningType", "Type of clean", InputFieldTypes.Choice, Required: true,
                Options: [new("standard", "Standard"), new("deep", "Deep clean")]),
            new("frequency", "How often", InputFieldTypes.Choice, Required: true,
                Options: [new("once", "One time"), new("weekly", "Weekly"), new("biweekly", "Every two weeks"), new("monthly", "Monthly")]),
        ]);
        var detailing = new InputSchemaDefinition(
        [
            new("vehicleType", "Vehicle type", InputFieldTypes.Choice, Required: true,
                Options: [new("sedan", "Sedan"), new("suv", "SUV"), new("truck", "Truck"), new("van", "Van")]),
            new("package", "Package", InputFieldTypes.Choice, Required: true,
                Options: [new("exterior", "Exterior wash"), new("interior", "Interior detail"), new("full", "Full detail")]),
        ]);

        (string Slug, string Name, string Description, CategoryStatus Status, string[] Synonyms, string? Model, InputSchemaDefinition? Schema)[] categories =
        [
            ("residential-cleaning", "Cleaning", "Home and apartment cleaning.", CategoryStatus.Active,
                ["maid", "housekeeping", "house cleaning", "deep clean"], "calculated", cleaning),
            ("mobile-car-detailing", "Car care", "Mobile washing and detailing at your location.", CategoryStatus.Active,
                ["car wash", "detailing", "auto detail"], "fixed", detailing),
            ("handyman", "Handyman", "Repairs and small jobs around the home.", CategoryStatus.ComingSoon,
                ["repairs", "fix"], null, null),
            ("internet", "Internet", "Compare internet plans for your address.", CategoryStatus.ComingSoon, ["wifi", "broadband"], null, null),
            ("electricity", "Electricity", "Compare electricity plans.", CategoryStatus.ComingSoon, ["power", "energy"], null, null),
        ];

        var existing = await db.Set<Category>().Select(c => c.Slug).ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var order = 0;
        foreach (var c in categories)
        {
            order += 10;
            if (existing.Contains(c.Slug)) continue;
            var category = new Category
            {
                Id = Guid.CreateVersion7(), Slug = c.Slug, Name = c.Name, Description = c.Description, Status = c.Status,
                SortOrder = order, Synonyms = [.. c.Synonyms], CreatedAtUtc = now,
            };
            db.Set<Category>().Add(category);
            if (c.Model is not null && c.Schema is not null)
                db.Set<ServiceSchema>().Add(new ServiceSchema
                {
                    Id = Guid.CreateVersion7(), CategoryId = category.Id, Version = 1, PricingModelKey = c.Model,
                    InputSchemaJson = c.Schema.ToJson(), PublishedAtUtc = now,
                });
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
