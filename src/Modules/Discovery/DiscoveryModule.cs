using Marketplace.Modules.Discovery.Configuration;
using Marketplace.Modules.Discovery.BusinessObjects;
using Marketplace.Modules.Discovery.Endpoints;
using Marketplace.Modules.Discovery.ExternalServices;
using Marketplace.Modules.Discovery.Managers;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Discovery;

/// <summary>
/// Composition root of the Discovery module: location, search, comparison and quotes for
/// guests and consumers. It owns no tables; it combines Catalog, Pricing and Providers.
/// </summary>
public sealed class DiscoveryModule : IModule
{
    public string Name => "Discovery";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<DiscoveryOptions>(DiscoveryOptions.Section);
        services.AddSingleton<SandboxOutsideListingSource>();
        services.AddSingleton<NoOutsideListingSource>();
        services.AddTransient<IOutsideListingSource>(provider =>
            provider.GetRequiredService<IOptions<DiscoveryOptions>>().Value.OutsideListingsProvider == OutsideListingRules.Sandbox
                ? provider.GetRequiredService<SandboxOutsideListingSource>()
                : provider.GetRequiredService<NoOutsideListingSource>());
        services.AddScoped<IDiscoveryManager, DiscoveryManager>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => DiscoveryEndpoints.Map(endpoints);
}
