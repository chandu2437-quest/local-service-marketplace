using Marketplace.Modules.Reviews.Configuration;
using Marketplace.Modules.Reviews.DataAccess;
using Marketplace.Modules.Reviews.Endpoints;
using Marketplace.Modules.Reviews.Managers;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Reviews;

/// <summary>Composition root of the Reviews module: verified reviews of completed bookings and their moderation (ADR 0013).</summary>
public sealed class ReviewsModule : IModule
{
    public string Name => "Reviews";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<ReviewsOptions>(ReviewsOptions.Section);
        services.AddScoped<IReviewStore, ReviewStore>();
        services.AddScoped<ReviewManager>();
        services.AddScoped<IReviewManager>(provider => provider.GetRequiredService<ReviewManager>());
        services.AddScoped<IProviderRatings>(provider => provider.GetRequiredService<ReviewManager>());
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReviewsModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => ReviewEndpoints.Map(endpoints);
}
