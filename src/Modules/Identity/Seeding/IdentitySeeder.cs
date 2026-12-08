using Marketplace.Modules.Identity.Configuration;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.Modules.Identity.ExternalServices;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Identity.Seeding;

internal sealed class IdentitySeeder(
    IMarketplaceDb db, ILocalIdentityProvider identityProvider, IOptions<AuthOptions> options, TimeProvider clock)
    : ISeedContributor
{
    public int Order => 10;

    public Task SeedReferenceDataAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Fictional people for local development. Each gets a sign-in account (when sample
    /// accounts are enabled) whose id is the user's identity subject.
    /// </summary>
    public async Task SeedDemoDataAsync(CancellationToken cancellationToken)
    {
        (Guid Id, string Key, string Name, PlatformRole Role)[] people =
        [
            (DemoIds.Users.Admin, "admin", "Avery Admin", PlatformRole.Admin),
            (DemoIds.Users.Support, "support", "Sam Support", PlatformRole.Support),
            (DemoIds.Users.Consumer, "consumer", "Casey Consumer", PlatformRole.None),
            (DemoIds.Users.SparkleOwner, "sparkle-owner", "Olivia Owner (Sparkle & Shine)", PlatformRole.None),
            (DemoIds.Users.SparkleStaff, "sparkle-staff", "Stefan Staff (Sparkle & Shine)", PlatformRole.None),
            (DemoIds.Users.LoneStarOwner, "lonestar-owner", "Luis Owner (Lone Star Detailing)", PlatformRole.None),
            (DemoIds.Users.MariaOwner, "maria", "Maria Individual (Maria's Home Cleaning)", PlatformRole.None),
            (DemoIds.Users.TrinityOwner, "trinity-owner", "Tariq Owner (Trinity Movers)", PlatformRole.None),
            (DemoIds.Users.CarefulOwner, "careful-owner", "Carmen Owner (Coppell Careful Moving)", PlatformRole.None),
            (DemoIds.Users.KitchenOwner, "kitchen-owner", "Kofi Owner (Las Colinas Catering Kitchen)", PlatformRole.None),
            (DemoIds.Users.MasalaOwner, "masala-owner", "Meera Owner (Masala & Mesquite Catering)", PlatformRole.None),
            (DemoIds.Users.GoldenHourOwner, "goldenhour-owner", "Grace Owner (Golden Hour Photo Studio)", PlatformRole.None),
            (DemoIds.Users.BluebonnetOwner, "bluebonnet-owner", "Ben Owner (Bluebonnet Event Photography)", PlatformRole.None),
        ];

        var existing = await db.Set<User>().Where(u => u.Email.EndsWith(DemoIds.DemoEmailSuffix)).ToListAsync(cancellationToken);
        foreach (var person in people)
        {
            var subject = person.Id.ToString();
            var user = existing.FirstOrDefault(u => u.Id == person.Id);
            if (user is null)
                db.Set<User>().Add(new User
                {
                    Id = person.Id,
                    IdentitySubject = subject,
                    Email = $"{person.Key}{DemoIds.DemoEmailSuffix}",
                    DisplayName = person.Name,
                    PlatformRole = person.Role,
                    CreatedAtUtc = clock.GetUtcNow(),
                });
            else if (user.IdentitySubject != subject)
                user.IdentitySubject = subject; // seeded before sign-in accounts existed
        }
        await db.SaveChangesAsync(cancellationToken);

        var settings = options.Value;
        if (!settings.DemoAccountsEnabled) return;
        foreach (var person in people)
        {
            if (await identityProvider.ExistsAsync(person.Id)) continue;
            var result = await identityProvider.RegisterAsync(
                $"{person.Key}{DemoIds.DemoEmailSuffix}", settings.DemoAccountPassword!, person.Name, person.Id, emailConfirmed: true);
            if (!result.Succeeded)
                throw new InvalidOperationException(
                    $"Could not create sample account '{person.Key}': {string.Join(" ", result.Errors.SelectMany(e => e.Value))}");
        }
    }
}
