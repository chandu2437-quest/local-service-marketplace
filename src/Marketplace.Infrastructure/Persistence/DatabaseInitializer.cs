using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Marketplace.Infrastructure.Persistence;

/// <summary>Applies migrations and seed data under the system actor, each in its own scope.</summary>
public sealed class DatabaseInitializer(IServiceScopeFactory scopes, ILogger<DatabaseInitializer> logger)
{
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = SystemScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Database migrations applied.");
    }

    public async Task SeedAsync(bool includeDemoData, CancellationToken cancellationToken = default)
    {
        await using var scope = SystemScope();
        var contributors = scope.ServiceProvider.GetServices<ISeedContributor>().OrderBy(c => c.Order).ToList();
        foreach (var contributor in contributors) await contributor.SeedReferenceDataAsync(cancellationToken);
        if (includeDemoData)
            foreach (var contributor in contributors) await contributor.SeedDemoDataAsync(cancellationToken);
        logger.LogInformation("Seed data applied (demo data: {IncludeDemoData}).", includeDemoData);
    }

    private AsyncServiceScope SystemScope()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
        return scope;
    }
}
