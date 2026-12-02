using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Payments.Seeding;

internal sealed class PaymentsSeeder(IMarketplaceDb db, TimeProvider clock) : ISeedContributor
{
    public int Order => 50;

    public Task SeedReferenceDataAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The sample providers have finished (sandbox) payout onboarding, so their services can be booked.</summary>
    public async Task SeedDemoDataAsync(CancellationToken cancellationToken)
    {
        Guid[] providers = [DemoIds.Providers.SparkleCleaning, DemoIds.Providers.LoneStarDetailing, DemoIds.Providers.MariaCleaning];
        var existing = await db.Set<PayoutAccount>().Where(a => providers.Contains(a.ProviderId)).Select(a => a.ProviderId).ToListAsync(cancellationToken);
        foreach (var providerId in providers.Except(existing))
            db.Set<PayoutAccount>().Add(new PayoutAccount
            {
                ProviderId = providerId, Processor = PaymentsOptions.SandboxProvider, ProcessorAccountId = $"acct_sbx_{providerId:N}",
                Status = PayoutStatus.Ready, UpdatedAtUtc = clock.GetUtcNow(),
            });
        await db.SaveChangesAsync(cancellationToken);
    }
}
