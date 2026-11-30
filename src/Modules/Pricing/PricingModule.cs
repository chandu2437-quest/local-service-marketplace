using Marketplace.Modules.Pricing.Configuration;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Pricing;

/// <summary>Composition root of the Pricing module. Quotes and snapshots join in Sprint 3.</summary>
public sealed class PricingModule : IModule
{
    public string Name => "Pricing";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<PricingOptions>(PricingOptions.Section);
        services.AddSingleton<IPricingManager, PricingManager>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
