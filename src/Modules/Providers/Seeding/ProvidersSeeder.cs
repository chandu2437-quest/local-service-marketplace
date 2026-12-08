using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Marketplace.Modules.Providers.Seeding;

internal sealed class ProvidersSeeder(IMarketplaceDb db, TimeProvider clock) : ISeedContributor
{
    public const string Individual = "individual";
    public const string Organization = "organization";

    public int Order => 20;

    public async Task SeedReferenceDataAsync(CancellationToken cancellationToken)
    {
        ProviderTypeDefinition[] types =
        [
            new() { Key = Individual, Name = "Individual", SortOrder = 10, MaxMembers = 1,
                Description = "An independent professional working alone." },
            new() { Key = Organization, Name = "Organization", SortOrder = 20, MaxMembers = null,
                Description = "A business with an owner and staff." },
        ];
        var existing = await db.Set<ProviderTypeDefinition>().Select(t => t.Key).ToListAsync(cancellationToken);
        db.Set<ProviderTypeDefinition>().AddRange(types.Where(t => !existing.Contains(t.Key)));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Fictional businesses in and around Irving, Texas.</summary>
    public async Task SeedDemoDataAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        (Guid Id, string Type, string Slug, string Name, string About, string City, string Postal, double Lat, double Lon, int RadiusKm,
            (Guid UserId, ProviderRole Role)[] Members)[] providers =
        [
            (DemoIds.Providers.SparkleCleaning, Organization, "sparkle-and-shine-cleaning", "Sparkle & Shine Cleaning Co.",
                "Fictional residential cleaning team serving Irving and Las Colinas.", "Irving", "75039", 32.8721, -96.9389, 20,
                [(DemoIds.Users.SparkleOwner, ProviderRole.Owner), (DemoIds.Users.SparkleStaff, ProviderRole.Staff)]),
            (DemoIds.Providers.LoneStarDetailing, Organization, "lone-star-mobile-detailing", "Lone Star Mobile Detailing",
                "Fictional mobile car detailing that comes to your driveway.", "Irving", "75061", 32.8266, -96.9634, 25,
                [(DemoIds.Users.LoneStarOwner, ProviderRole.Owner)]),
            (DemoIds.Providers.MariaCleaning, Individual, "marias-home-cleaning", "Maria's Home Cleaning",
                "Fictional independent cleaner for apartments and small homes.", "Irving", "75062", 32.8479, -96.9742, 12,
                [(DemoIds.Users.MariaOwner, ProviderRole.Owner)]),
            (DemoIds.Providers.TrinityMovers, Organization, "trinity-movers", "Trinity Movers",
                "Fictional local moving crew for apartments and houses across Irving and nearby cities.", "Irving", "75038", 32.8721, -96.9905, 40,
                [(DemoIds.Users.TrinityOwner, ProviderRole.Owner)]),
            (DemoIds.Providers.CarefulMoving, Organization, "coppell-careful-moving", "Coppell Careful Moving",
                "Fictional movers who specialise in packing and fragile items.", "Coppell", "75019", 32.9546, -97.0150, 35,
                [(DemoIds.Users.CarefulOwner, ProviderRole.Owner)]),
            (DemoIds.Providers.CateringKitchen, Organization, "las-colinas-catering-kitchen", "Las Colinas Catering Kitchen",
                "Fictional caterer for office lunches, family parties and weddings.", "Irving", "75039", 32.8721, -96.9389, 40,
                [(DemoIds.Users.KitchenOwner, ProviderRole.Owner)]),
            (DemoIds.Providers.MasalaCatering, Organization, "masala-and-mesquite-catering", "Masala & Mesquite Catering",
                "Fictional caterer serving Indian and Texas barbecue menus, with vegetarian options.", "Irving", "75063", 32.9216, -96.9617, 40,
                [(DemoIds.Users.MasalaOwner, ProviderRole.Owner)]),
            (DemoIds.Providers.GoldenHourPhoto, Individual, "golden-hour-photo-studio", "Golden Hour Photo Studio",
                "Fictional photographer for weddings, birthdays and family portraits.", "Irving", "75062", 32.8479, -96.9742, 50,
                [(DemoIds.Users.GoldenHourOwner, ProviderRole.Owner)]),
            (DemoIds.Providers.BluebonnetPhoto, Organization, "bluebonnet-event-photography", "Bluebonnet Event Photography",
                "Fictional two-photographer team for weddings and corporate events.", "Coppell", "75019", 32.9546, -97.0150, 50,
                [(DemoIds.Users.BluebonnetOwner, ProviderRole.Owner)]),
        ];

        var existing = await db.Set<Provider>().Select(p => p.Id).ToListAsync(cancellationToken);
        foreach (var p in providers.Where(p => !existing.Contains(p.Id)))
        {
            db.Set<Provider>().Add(new Provider
            {
                Id = p.Id, TypeKey = p.Type, Slug = p.Slug, DisplayName = p.Name, About = p.About,
                Status = ProviderStatus.Active, TimeZoneId = "America/Chicago", CreatedAtUtc = now, UpdatedAtUtc = now,
            });
            db.Set<ProviderLocation>().Add(new ProviderLocation
            {
                Id = Guid.CreateVersion7(), ProviderId = p.Id, City = p.City, Region = "TX", PostalCode = p.Postal,
                CountryCode = "US", Position = new Point(p.Lon, p.Lat) { SRID = 4326 },
                ServiceRadiusMeters = p.RadiusKm * 1000, IsPrimary = true,
            });
            db.Set<ProviderVerification>().Add(new ProviderVerification
            {
                Id = Guid.CreateVersion7(), ProviderId = p.Id, Status = VerificationStatus.Approved,
                LegalName = p.Name + " (fictional)", SubmittedAtUtc = now, ReviewedByUserId = DemoIds.Users.Admin,
                ReviewReason = "Seeded sandbox provider.", ReviewedAtUtc = now,
            });
            foreach (var member in p.Members)
                db.Set<Membership>().Add(new Membership
                {
                    Id = Guid.CreateVersion7(), ProviderId = p.Id, UserId = member.UserId, Role = member.Role, CreatedAtUtc = now,
                });
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
