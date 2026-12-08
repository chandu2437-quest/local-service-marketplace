using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.Modules.Pricing.BusinessObjects;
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

    /// <summary>The sample categories, some priced instantly and some by quote, plus coming-soon placeholders.</summary>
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

        var moving = new InputSchemaDefinition(
        [
            // Nothing is required: people see who is available first, and the details go into their request.
            new("homeSize", "Size of home", InputFieldTypes.Choice,
                Options: [new("studio", "Studio"), new("one", "1 bedroom"), new("two", "2 bedrooms"), new("three", "3 bedrooms"), new("four", "4 or more bedrooms")]),
            new("destination", "Moving to (city or ZIP)", InputFieldTypes.Text),
            new("packing", "Packing needed", InputFieldTypes.Boolean),
            new("access", "Stairs or elevator", InputFieldTypes.Choice,
                Options: [new("ground", "Ground floor"), new("stairs", "Stairs"), new("elevator", "Elevator")],
                HelpText: "At either address. Mention a reserved elevator time in your description."),
            new("fragile", "Fragile or heavy items", InputFieldTypes.Text, HelpText: "For example a piano, a safe or glass furniture."),
        ]);
        var catering = new InputSchemaDefinition(
        [
            new("guests", "Number of guests", InputFieldTypes.Integer, Min: 5, Max: 1000),
            new("serviceStyle", "Service style", InputFieldTypes.Choice,
                Options: [new("dropoff", "Drop-off"), new("buffet", "Buffet"), new("plated", "Plated"), new("stations", "Food stations")]),
            new("dietary", "Dietary needs and allergies", InputFieldTypes.Text, HelpText: "The caterer confirms what they can safely provide."),
            new("staff", "Serving staff needed", InputFieldTypes.Boolean),
            new("cleanup", "Setup and cleanup needed", InputFieldTypes.Boolean),
        ]);
        var photography = new InputSchemaDefinition(
        [
            new("hours", "Hours of coverage", InputFieldTypes.Integer, Required: true, Min: 1, Max: 12),
            new("eventType", "Occasion", InputFieldTypes.Choice, Required: true,
                Options: [new("wedding", "Wedding"), new("party", "Birthday or party"), new("corporate", "Corporate event"), new("portrait", "Family or portrait")]),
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
            // Added after the first five: new ones go at the end so existing databases keep their order.
            ("moving", "Moving", "Local movers for apartments and houses, with packing if you need it.", CategoryStatus.Active,
                ["movers", "relocation", "packing", "move house"], "quote", moving),
            ("catering", "Catering", "Food for parties, weddings and office events.", CategoryStatus.Active,
                ["caterer", "food", "buffet", "party food", "event planning"], "quote", catering),
            ("event-photography", "Photography", "Photographers for weddings, parties and portraits.", CategoryStatus.Active,
                ["photographer", "photo shoot", "wedding photos", "portraits", "event planning"], "calculated", photography),
        ];

        var now = clock.GetUtcNow();
        var existing = await db.Set<Category>().Select(c => c.Slug).ToListAsync(cancellationToken);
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
        await SeedServicesAsync(now, cancellationToken);
    }

    /// <summary>Fictional service menus for the three sample providers. Prices are invented.</summary>
    private async Task SeedServicesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // A sample business that already has a service is left alone, so new samples reach existing databases.
        var withServices = await db.Set<Service>().Where(s => DemoIds.Providers.All.Contains(s.ProviderId))
            .Select(s => s.ProviderId).Distinct().ToListAsync(cancellationToken);

        static PriceRules Cleaning(long basePrice, long perBedroom, long perBathroom, long deep, long weekly, params PriceAddOn[] addOns) =>
            new("USD", basePrice, null,
            [
                new("bedrooms", AdjustmentKinds.PerUnit, Amount: perBedroom),
                new("bathrooms", AdjustmentKinds.PerUnit, Amount: perBathroom),
                new("cleaningType", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["deep"] = deep }),
                new("frequency", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["weekly"] = weekly, ["biweekly"] = weekly / 2 }),
            ], addOns);

        var detailing = new PriceRules("USD", 4900, null,
        [
            new("vehicleType", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["suv"] = 1500, ["truck"] = 2000, ["van"] = 2500 }),
            new("package", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["interior"] = 5000, ["full"] = 10000 }),
        ], [new("wax", "Hand wax", 3500), new("engine", "Engine bay clean", 3000)]);

        static PriceRules Photography(long basePrice, long perHour, long wedding, params PriceAddOn[] addOns) =>
            new("USD", basePrice, null,
            [
                new("hours", AdjustmentKinds.PerUnit, Amount: perHour),
                new("eventType", AdjustmentKinds.Option, OptionAmounts: new Dictionary<string, long> { ["wedding"] = wedding }),
            ], addOns);

        // Rules are null for services priced by quote.
        (Guid ProviderId, string Category, string Name, string Description, int Minutes, PriceRules? Rules)[] menu =
        [
            (DemoIds.Providers.SparkleCleaning, "residential-cleaning", "Home cleaning",
                "Two-person team. Supplies included. Kitchens, bathrooms, floors and dusting.", 120,
                Cleaning(6500, 1000, 1500, 4500, -1000, new PriceAddOn("oven", "Inside oven", 2500), new PriceAddOn("fridge", "Inside fridge", 2000))),
            (DemoIds.Providers.MariaCleaning, "residential-cleaning", "Apartment cleaning",
                "Independent cleaner for apartments and small homes. Bring-your-own supplies on request.", 150,
                Cleaning(5500, 900, 1200, 4000, -800, new PriceAddOn("laundry", "One load of laundry", 1500))),
            (DemoIds.Providers.LoneStarDetailing, "mobile-car-detailing", "Mobile detailing",
                "We come to your driveway or office car park with water and power.", 90, detailing),
            (DemoIds.Providers.TrinityMovers, "moving", "Local move",
                "Truck and a crew of two or three. Furniture blankets, dollies and basic disassembly included. Written estimate before the day.", 240, null),
            (DemoIds.Providers.CarefulMoving, "moving", "Full-service move with packing",
                "We pack, move and unpack. Boxes and wrapping for fragile items included. Written estimate before the day.", 360, null),
            (DemoIds.Providers.CateringKitchen, "catering", "Event catering",
                "Buffet, plated or drop-off menus for 10 to 300 guests. Serving staff, equipment and cleanup on request.", 240, null),
            (DemoIds.Providers.MasalaCatering, "catering", "Indian and barbecue catering",
                "North Indian, South Indian and smoked barbecue menus. Vegetarian and vegan menus available.", 240, null),
            (DemoIds.Providers.GoldenHourPhoto, "event-photography", "Event and portrait photography",
                "One photographer. Edited photos in an online gallery within two weeks.", 120,
                Photography(10000, 9000, 20000, new PriceAddOn("prints", "Printed album", 15000))),
            (DemoIds.Providers.BluebonnetPhoto, "event-photography", "Two-photographer event coverage",
                "Two photographers so nothing is missed. Edited photos in an online gallery within three weeks.", 180,
                Photography(20000, 15000, 30000, new PriceAddOn("video", "Highlights video", 40000), new PriceAddOn("prints", "Printed album", 18000))),
        ];

        foreach (var item in menu.Where(item => !withServices.Contains(item.ProviderId)))
        {
            var category = await db.Set<Category>().FirstAsync(c => c.Slug == item.Category, cancellationToken);
            var schema = await db.Set<ServiceSchema>().Where(s => s.CategoryId == category.Id)
                .OrderByDescending(s => s.Version).FirstAsync(cancellationToken);
            var service = new Service
            {
                Id = Guid.CreateVersion7(), ProviderId = item.ProviderId, CategoryId = category.Id, SchemaId = schema.Id,
                Name = item.Name, Description = item.Description, DurationMinutes = item.Minutes,
                Status = ServiceStatus.Published, CurrentPriceVersion = item.Rules is null ? 0 : 1, CreatedAtUtc = now, UpdatedAtUtc = now,
            };
            db.Set<Service>().Add(service);
            if (item.Rules is { } rules)
                db.Set<ServicePriceVersion>().Add(new ServicePriceVersion
                {
                    Id = Guid.CreateVersion7(), ServiceId = service.Id, ProviderId = item.ProviderId, Version = 1,
                    RulesJson = rules.ToJson(), Currency = rules.Currency!, EffectiveAtUtc = now,
                });
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
