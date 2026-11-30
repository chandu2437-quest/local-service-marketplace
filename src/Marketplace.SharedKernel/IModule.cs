using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.SharedKernel;

/// <summary>Contract every feature module implements so the host can compose the monolith.</summary>
public interface IModule
{
    string Name { get; }
    void AddServices(IServiceCollection services);
    void ConfigureModel(ModelBuilder modelBuilder);
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
