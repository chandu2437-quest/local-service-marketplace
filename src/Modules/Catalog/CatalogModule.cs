using Marketplace.SharedKernel;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Catalog;

/// <summary>Composition root of the Catalog module. See docs/architecture/layering.md.</summary>
public sealed class CatalogModule : IModule
{
    public string Name => "Catalog";

    /// <summary>Register this module's managers, data access, external services and options.</summary>
    public void AddServices(IServiceCollection services)
    {
    }

    /// <summary>Apply the EF Core mappings of this module's data objects.</summary>
    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogModule).Assembly);

    /// <summary>Map this module's HTTP endpoints.</summary>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
