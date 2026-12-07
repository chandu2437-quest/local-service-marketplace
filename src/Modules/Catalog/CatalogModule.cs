using Marketplace.Modules.Catalog.DataAccess;
using Marketplace.Modules.Catalog.Endpoints;
using Marketplace.Modules.Catalog.Managers;
using Marketplace.Modules.Catalog.Seeding;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.ModuleContracts;
using Marketplace.SharedKernel.Seeding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Marketplace.SharedKernel.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Catalog;

/// <summary>Composition root of the Catalog module. See docs/architecture/layering.md.</summary>
public sealed class CatalogModule : IModule
{
    public string Name => "Catalog";

    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<ICatalogStore, CatalogStore>();
        services.AddScoped<ICatalogManager, CatalogManager>();
        services.AddScoped<IServiceStore, ServiceStore>();
        services.AddScoped<IServiceManager, ServiceManager>();
        services.AddScoped<IDealStore, DealStore>();
        services.AddScoped<IDealManager, DealManager>();
        services.AddScoped<IServiceOfferManager, ServiceOfferManager>();
        services.AddScoped<IServiceCatalog, ServiceCatalog>();
        services.AddScoped<ISeedContributor, CatalogSeeder>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        CatalogEndpoints.Map(endpoints);
        CatalogEndpoints.MapServices(endpoints);
        if (endpoints.ServiceProvider.GetRequiredService<IOptions<FeatureFlagsOptions>>().Value.LocalDeals) DealEndpoints.Map(endpoints);
    }
}
