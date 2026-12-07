using Marketplace.Modules.Operations.Configuration;
using Marketplace.Modules.Operations.DataAccess;
using Marketplace.Modules.Operations.Endpoints;
using Marketplace.Modules.Operations.Managers;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Operations;

/// <summary>
/// Composition root of the Operations module (ADR 0012): support cases, and what platform
/// staff see of the platform itself (audit log, events that could not be delivered, feature flags).
/// </summary>
public sealed class OperationsModule : IModule
{
    public string Name => "Operations";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<OperationsOptions>(OperationsOptions.Section);
        services.AddScoped<ICaseStore, CaseStore>();
        services.AddScoped<ICaseManager, CaseManager>();
        services.AddScoped<IPlatformManager, PlatformManager>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OperationsModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => OperationsEndpoints.Map(endpoints);
}
