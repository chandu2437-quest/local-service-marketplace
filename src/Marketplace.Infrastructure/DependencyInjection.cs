using Marketplace.Infrastructure.Configuration;
using Marketplace.Infrastructure.ExternalServices;
using Marketplace.Infrastructure.Persistence;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Infrastructure;

public static class DependencyInjection
{
    public const string ReadinessTag = "ready";

    /// <summary>Registers persistence, the current actor and shared adapters.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddValidatedOptions<DatabaseOptions>(DatabaseOptions.Section);
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();
        services.AddValidatedOptions<EmailOptions>(EmailOptions.Section);
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        services.AddSingleton(TimeProvider.System);

        // Email: the sandbox adapter is the only one so far. A real provider registers here by Email:Provider.
        services.AddSingleton<SandboxEmailSender>();
        services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<SandboxEmailSender>());
        services.AddSingleton<ISandboxMailbox>(provider => provider.GetRequiredService<SandboxEmailSender>());

        services.AddScoped<ActorContext>();
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<ActorContext>());

        services.AddDbContext<MarketplaceDbContext>((provider, builder) =>
        {
            var database = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            builder.UseSqlServer(database.ConnectionString, sql =>
            {
                sql.UseNetTopologySuite();
                sql.CommandTimeout(database.CommandTimeoutSeconds);
                sql.MigrationsAssembly(typeof(MarketplaceDbContext).Assembly.FullName);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "platform");
            });
        });
        services.AddScoped<IMarketplaceDb>(provider => provider.GetRequiredService<MarketplaceDbContext>());
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<DatabaseInitializer>();
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: [ReadinessTag]);
        return services;
    }
}
