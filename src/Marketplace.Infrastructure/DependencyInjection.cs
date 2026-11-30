using Marketplace.Infrastructure.Configuration;
using Marketplace.Infrastructure.Persistence;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers persistence and shared external-service adapters.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddValidatedOptions<DatabaseOptions>(DatabaseOptions.Section);
        services.AddSingleton(TimeProvider.System);

        services.AddDbContext<MarketplaceDbContext>((provider, builder) =>
        {
            var database = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            builder.UseSqlServer(database.ConnectionString, sql =>
            {
                sql.UseNetTopologySuite();
                sql.CommandTimeout(database.CommandTimeoutSeconds);
                sql.EnableRetryOnFailure();
                sql.MigrationsAssembly(typeof(MarketplaceDbContext).Assembly.FullName);
            });
        });
        services.AddScoped<IMarketplaceDb>(provider => provider.GetRequiredService<MarketplaceDbContext>());
        return services;
    }
}
