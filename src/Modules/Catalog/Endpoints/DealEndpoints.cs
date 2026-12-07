using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.Contracts;
using Marketplace.Modules.Catalog.Managers;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Catalog.Endpoints;

/// <summary>Deals. Mapped only while <c>FeatureFlags:LocalDeals</c> is on.</summary>
internal static class DealEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/providers/{slug}/deals", async Task<Ok<PublicDealResponse[]>> (
                string slug, IProviderDirectory providers, IDealManager manager, CancellationToken ct) =>
            {
                var provider = await providers.FindBySlugAsync(slug, ct);
                if (provider is not { IsActive: true }) throw Errors.NotFound("Provider not found.");
                return TypedResults.Ok((await manager.ListLiveAsync([provider.Id], ct)).Select(ToResponse).ToArray());
            })
            .WithName("ListProviderDeals").WithTags("Deals").WithSummary("Deals in force at an active provider.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        var portal = endpoints.MapGroup("/provider").WithTags("Provider portal").RequireAuthorization();

        portal.MapGet("/organizations/{providerId:guid}/deals", async Task<Ok<DealResponse[]>> (Guid providerId, IDealManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListForProviderAsync(providerId, ct)).Select(ToResponse).ToArray()))
            .WithName("ListDeals").ProducesProblem(StatusCodes.Status403Forbidden);

        portal.MapPost("/organizations/{providerId:guid}/deals", async Task<Created<DealResponse>> (
                Guid providerId, CreateDealRequest body, IDealManager manager, CancellationToken ct) =>
                TypedResults.Created((string?)null, ToResponse(await manager.CreateAsync(providerId,
                    new NewDeal(body.ServiceId, body.Title, body.PercentOff, body.StartsAtUtc, body.EndsAtUtc), ct))))
            .WithName("CreateDeal")
            .WithSummary("A percentage off one published, priced service for a limited time. One deal per service at a time (409 deal.service_has_deal).")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapPost("/deals/{dealId:guid}/end", async Task<Ok<DealResponse>> (Guid dealId, IDealManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.EndAsync(dealId, ct))))
            .WithName("EndDeal").WithSummary("Ends a deal now. Prices already saved as quotes keep it until they expire.")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);
    }

    public static PublicDealResponse ToResponse(PublicDeal d) =>
        new(d.Id, d.ServiceId, d.ServiceName, d.CategorySlug, d.Title, d.PercentOff, d.EndsAtUtc, d.FromAmount, d.Currency);

    private static DealResponse ToResponse(DealView d) =>
        new(d.Id, d.ProviderId, d.ServiceId, d.ServiceName, d.Title, d.PercentOff, d.StartsAtUtc, d.EndsAtUtc, d.State);
}
