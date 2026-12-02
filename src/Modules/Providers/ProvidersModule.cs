using Marketplace.Modules.Providers.DataAccess;
using Marketplace.Modules.Providers.Endpoints;
using Marketplace.Modules.Providers.ExternalServices;
using Marketplace.Modules.Providers.Managers;
using Marketplace.Modules.Providers.Seeding;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.ModuleContracts;
using Marketplace.SharedKernel.Seeding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Providers;

/// <summary>Composition root of the Providers module. See docs/architecture/layering.md.</summary>
public sealed class ProvidersModule : IModule
{
    public string Name => "Providers";

    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<IProviderStore, ProviderStore>();
        services.AddScoped<IProviderManager, ProviderManager>();
        services.AddScoped<MembershipManager>();
        services.AddScoped<IMembershipManager>(provider => provider.GetRequiredService<MembershipManager>());
        services.AddScoped<IMembershipReader>(provider => provider.GetRequiredService<MembershipManager>());
        services.AddScoped<ProviderOnboardingManager>();
        services.AddScoped<IProviderOnboardingManager>(provider => provider.GetRequiredService<ProviderOnboardingManager>());
        services.AddScoped<IProviderDirectory, ProviderDirectory>();
        services.AddScoped<IProviderLocator, ProviderLocator>();
        services.AddSingleton<IGeocoder, SandboxGeocoder>();
        services.AddScoped<ISeedContributor, ProvidersSeeder>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProvidersModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => ProviderEndpoints.Map(endpoints);
}
