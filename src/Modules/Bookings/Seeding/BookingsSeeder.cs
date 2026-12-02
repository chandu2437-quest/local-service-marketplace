using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Bookings.Seeding;

internal sealed class BookingsSeeder(IMarketplaceDb db) : ISeedContributor
{
    public int Order => 40;

    public Task SeedReferenceDataAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Fictional working hours for the sample providers: Monday to Saturday, 8 am to 6 pm.</summary>
    public async Task SeedDemoDataAsync(CancellationToken cancellationToken)
    {
        Guid[] providers = [DemoIds.Providers.SparkleCleaning, DemoIds.Providers.LoneStarDetailing, DemoIds.Providers.MariaCleaning];
        var withHours = await db.Set<AvailabilityWindow>().Where(w => providers.Contains(w.ProviderId)).Select(w => w.ProviderId).Distinct().ToListAsync(cancellationToken);
        foreach (var providerId in providers.Except(withHours))
        {
            db.Set<ProviderSchedule>().Add(new ProviderSchedule { ProviderId = providerId, TravelBufferMinutes = 30 });
            foreach (var day in Enum.GetValues<DayOfWeek>().Where(d => d != DayOfWeek.Sunday))
                db.Set<AvailabilityWindow>().Add(new AvailabilityWindow
                {
                    Id = Guid.CreateVersion7(), ProviderId = providerId, Day = day, StartMinute = 8 * 60, EndMinute = 18 * 60,
                });
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
