using Marketplace.Modules.Requests.BusinessObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.Modules.Requests.Contracts;
using Marketplace.Modules.Requests.Managers;
using Marketplace.SharedKernel.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Requests.Endpoints;

internal static class RequestEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var requests = endpoints.MapGroup("/requests").WithTags("Requests").RequireAuthorization();

        requests.MapPost("", async Task<Created<RequestResponse>> (CreateRequestRequest body, IRequestManager manager, CancellationToken ct) =>
            {
                var request = await manager.CreateAsync(
                    new NewRequest(body.CategoryId, body.Description, body.Location, body.PreferredDate, body.BudgetMin, body.BudgetMax), ct);
                return TypedResults.Created($"/v1/requests/{request.Id}", ToResponse(request));
            })
            .WithName("CreateRequest")
            .WithSummary("Publishes a request for offers and invites the first qualified providers nearby.")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        requests.MapGet("", async Task<Ok<RequestResponse[]>> (IRequestManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListMineAsync(ct)).Select(ToResponse).ToArray()))
            .WithName("ListMyRequests");

        requests.MapGet("/{requestId:guid}", async Task<Ok<RequestResponse>> (Guid requestId, IRequestManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetAsync(requestId, ct))))
            .WithName("GetRequest").ProducesProblem(StatusCodes.Status404NotFound);

        requests.MapPost("/{requestId:guid}/withdraw", async Task<Ok<RequestResponse>> (Guid requestId, IRequestManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.WithdrawAsync(requestId, ct))))
            .WithName("WithdrawRequest").ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        requests.MapPost("/{requestId:guid}/offers", async Task<Created<OpportunityResponse>> (
                Guid requestId, SubmitOfferRequest body, IOpportunityManager manager, CancellationToken ct) =>
            {
                if (body.ProviderId is not { } providerId) throw Errors.Invalid("providerId", "Say which business the offer is from.");
                var opportunity = await manager.SubmitOfferAsync(providerId, requestId,
                    new NewOffer(body.ServiceId, body.Amount, body.DurationMinutes, body.Included, body.Exclusions, body.ValidUntilUtc), ct);
                return TypedResults.Created($"/v1/provider/organizations/{providerId}/opportunities/{requestId}", ToResponse(opportunity));
            })
            .WithName("SubmitOffer")
            .WithSummary("An invited provider's owner offers a price for a request.")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        var offers = endpoints.MapGroup("/offers").WithTags("Requests").RequireAuthorization();

        offers.MapPost("/{offerId:guid}/accept", async Task<Ok<RequestResponse>> (Guid offerId, IRequestManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.AcceptOfferAsync(offerId, ct))))
            .WithName("AcceptOffer")
            .WithSummary("Accepts one offer and freezes its price as a quote to book with. A request has at most one accepted offer.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        offers.MapPost("/{offerId:guid}/decline", async Task<Ok<RequestResponse>> (Guid offerId, IRequestManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.DeclineOfferAsync(offerId, ct))))
            .WithName("DeclineOffer").ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        offers.MapPost("/{offerId:guid}/release", async Task<Ok<RequestResponse>> (Guid offerId, IRequestManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.ReleaseOfferAsync(offerId, ct))))
            .WithName("ReleaseOffer")
            .WithSummary("Lets go of the accepted offer before it is booked, so another offer can be accepted.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        var opportunities = endpoints.MapGroup("/provider/organizations/{providerId:guid}/opportunities").WithTags("Provider portal").RequireAuthorization();

        opportunities.MapGet("", async Task<Ok<OpportunityResponse[]>> (Guid providerId, IOpportunityManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListAsync(providerId, ct)).Select(ToResponse).ToArray()))
            .WithName("ListOpportunities")
            .WithSummary("Requests this business was invited to and can still answer, plus those it made an offer on.")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        opportunities.MapGet("/{requestId:guid}", async Task<Ok<OpportunityResponse>> (Guid providerId, Guid requestId, IOpportunityManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetAsync(providerId, requestId, ct))))
            .WithName("GetOpportunity").ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);

        opportunities.MapPost("/{requestId:guid}/dismiss", async Task<Ok<OpportunityResponse>> (Guid providerId, Guid requestId, IOpportunityManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.DismissAsync(providerId, requestId, ct))))
            .WithName("DismissOpportunity").ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost("/provider/organizations/{providerId:guid}/offers/{offerId:guid}/withdraw",
                async Task<Ok<OpportunityResponse>> (Guid providerId, Guid offerId, IOpportunityManager manager, CancellationToken ct) =>
                    TypedResults.Ok(ToResponse(await manager.WithdrawOfferAsync(providerId, offerId, ct))))
            .WithName("WithdrawOffer").WithTags("Provider portal").RequireAuthorization()
            .WithSummary("Takes back an offer nobody has accepted yet.")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapGet("/admin/requests", async Task<Ok<RequestResponse[]>> (RequestStatus? status, int? limit, IRequestManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListForStaffAsync(status, limit, ct)).Select(ToResponse).ToArray()))
            .WithName("AdminListRequests").WithTags("Admin").RequireAuthorization(Policies.PlatformStaff)
            .WithSummary("Requests of every consumer, newest first, with their offers. Read-only.")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static RequestResponse ToResponse(RequestView r) => new(
        r.Id, r.Reference, r.Status, r.CategoryId, r.CategoryName, r.Description, r.PostalCode, r.City, r.Region, r.PreferredDate,
        r.BudgetMin, r.BudgetMax, r.Currency, r.CreatedAtUtc, r.ExpiresAtUtc, r.InvitedProviders, r.CanWithdraw,
        [.. r.Offers.Select(o => new OfferResponse(o.Id, o.RequestId, o.ProviderId, o.ProviderName, o.ProviderSlug, o.ServiceId, o.ServiceName,
            o.Amount, o.Currency, o.DurationMinutes, o.Included, o.Exclusions, o.ValidUntilUtc, o.Status, o.CreatedAtUtc, o.QuoteId))]);

    private static OpportunityResponse ToResponse(OpportunityView o) => new(
        o.RequestId, o.Reference, o.Status, o.CategoryName, o.Description, o.PostalCode, o.City, o.Region, o.PreferredDate,
        o.BudgetMin, o.BudgetMax, o.Currency, o.InvitedAtUtc, o.RespondByUtc, o.Dismissed, o.CanOffer,
        o.Offer is null ? null : new OwnOfferResponse(o.Offer.Id, o.Offer.ServiceId, o.Offer.ServiceName, o.Offer.Amount, o.Offer.Currency,
            o.Offer.DurationMinutes, o.Offer.Included, o.Offer.Exclusions, o.Offer.ValidUntilUtc, o.Offer.Status, o.Offer.CreatedAtUtc),
        [.. o.Services.Select(s => new OfferableServiceResponse(s.Id, s.Name, s.DurationMinutes))]);
}
