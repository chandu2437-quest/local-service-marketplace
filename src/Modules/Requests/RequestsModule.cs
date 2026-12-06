using Marketplace.Modules.Requests.Configuration;
using Marketplace.Modules.Requests.DataAccess;
using Marketplace.Modules.Requests.Endpoints;
using Marketplace.Modules.Requests.Managers;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Messaging;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Requests;

/// <summary>
/// Composition root of the Requests module: customer requests, matching with providers and
/// offers (ADR 0011). Its endpoints exist only while <c>FeatureFlags:CustomerRequests</c> is on.
/// </summary>
public sealed class RequestsModule : IModule
{
    public string Name => "Requests";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<RequestsOptions>(RequestsOptions.Section);
        services.AddSingleton<IValidateOptions<RequestsOptions>, RequestsOptionsValidator>();
        services.AddScoped<IRequestStore, RequestStore>();
        services.AddScoped<RequestMatcher>();
        services.AddScoped<IRequestManager, RequestManager>();
        services.AddScoped<IOpportunityManager, OpportunityManager>();
        services.AddScoped<IRequestMaintenance, RequestMaintenance>();
        services.AddScoped<IOutboxHandler, BookedRequestHandler>();
        services.AddScoped<IQuoteUseGuard, OfferQuoteGuard>();
        services.AddHostedService<RequestSweepService>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RequestsModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        if (endpoints.ServiceProvider.GetRequiredService<IOptions<FeatureFlagsOptions>>().Value.CustomerRequests) RequestEndpoints.Map(endpoints);
    }
}
