using Marketplace.SharedKernel;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Identity;

/// <summary>Composition root of the Identity module. See docs/architecture/layering.md.</summary>
public sealed class IdentityModule : IModule
{
    public string Name => "Identity";

    /// <summary>Register this module's managers, data access, external services and options.</summary>
    public void AddServices(IServiceCollection services)
    {
    }

    /// <summary>Apply the EF Core mappings of this module's data objects.</summary>
    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityModule).Assembly);

    /// <summary>Map this module's HTTP endpoints.</summary>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
