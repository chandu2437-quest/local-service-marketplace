using Marketplace.Modules.Pricing.Configuration;
using Marketplace.Modules.Pricing.DataAccess;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Pricing;

/// <summary>Composition root of the Pricing module: the pricing engine and quote snapshots.</summary>
public sealed class PricingModule : IModule
{
    public string Name => "Pricing";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<PricingOptions>(PricingOptions.Section);
        services.AddSingleton<IPricingManager, PricingManager>();
        services.AddScoped<IQuoteStore, QuoteStore>();
        services.AddScoped<IQuoteManager, QuoteManager>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PricingModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
