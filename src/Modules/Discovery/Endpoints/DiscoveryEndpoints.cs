using System.Text.Json;
using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.Contracts;
using Marketplace.Modules.Discovery.BusinessObjects;
using Marketplace.Modules.Discovery.Contracts;
using Marketplace.Modules.Discovery.Managers;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Discovery.Endpoints;

internal static class DiscoveryEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("").WithTags("Discovery");

        group.MapGet("/locations", async Task<Ok<PlaceResponse>> (string? query, IDiscoveryManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.ResolvePlaceAsync(query, ct))))
            .WithName("ResolveLocation").WithSummary("Resolves a postal code or city to a place the marketplace knows.")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/search", async Task<Ok<TextSearchResponse>> (string? q, IDiscoveryManager manager, CancellationToken ct) =>
            {
                var result = await manager.SearchTextAsync(q, ct);
                return TypedResults.Ok(new TextSearchResponse(
                    [.. result.Categories.Select(c => new CategoryMatchResponse(c.Slug, c.Name, c.Description, c.Status, c.ActiveProviderCount))],
                    [.. result.Providers.Select(p => new ProviderMatchResponse(p.Slug, p.DisplayName, p.TypeName, p.City, p.Region))]));
            })
            .WithName("SearchText").WithSummary("Finds services by name or synonym and providers by name.")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/deals", async Task<Ok<LocalDealsResponse>> (string? location, IDiscoveryManager manager, CancellationToken ct) =>
            {
                var result = await manager.ListDealsAsync(location, ct);
                return TypedResults.Ok(new LocalDealsResponse(ToResponse(result.Place), [.. result.Deals.Select(d => new LocalDealResponse(
                    d.Deal.Id, d.Deal.ServiceId, d.Deal.ServiceName, d.Deal.CategorySlug, d.Deal.Title, d.Deal.PercentOff, d.Deal.EndsAtUtc, d.Deal.FromAmount,
                    d.Deal.Currency, d.Provider.Slug, d.Provider.DisplayName, d.Provider.IsVerified, d.Provider.City, d.Provider.Region))]));
            })
            .WithName("ListLocalDeals").WithSummary("Deals in force at providers serving a place, soonest to end first. Empty while deals are switched off.")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/listings/outside", async Task<Ok<OutsideListingsResponse>> (string? category, string? location, IDiscoveryManager manager, CancellationToken ct) =>
            {
                var result = await manager.ListOutsideAsync(category, location, ct);
                return TypedResults.Ok(new OutsideListingsResponse(ToResponse(result.Place), result.Source?.Name, result.Source?.IsSample ?? false,
                    [.. result.Listings.Select(l => new OutsideListingResponse(l.ExternalId, l.Name, l.Address, l.Rating, l.RatingCount, l.Phone, l.WebsiteUrl, l.SourceUrl))]));
            })
            .WithName("ListOutsideListings")
            .WithSummary("Businesses of one kind near a place that have not joined, from an outside source. Fetched on demand, never stored; empty while switched off.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/services/search", async Task<Ok<ServiceSearchResponse>> (
                string? category, string? location, string? scope, string? providerType, long? maxTotal, SearchSort? sort,
                bool? nearby, string? cursor, int? limit, IDiscoveryManager manager, CancellationToken ct) =>
            {
                var result = await manager.SearchServicesAsync(new ServiceSearchQuery(category, location, ParseScope(scope), providerType,
                    maxTotal, sort ?? SearchSort.Price, nearby ?? false, cursor, limit), ct);
                return TypedResults.Ok(new ServiceSearchResponse(ToResponse(result.Scope), ToResponse(result.Place), result.Currency,
                    [.. result.Priced.Select(ToResponse)], result.TotalPriced, result.NextCursor,
                    [.. result.QuoteRequired.Select(ToResponse)], result.IncludesNearby, result.NearbyOutsideAreaCount));
            })
            .WithName("SearchServices")
            .WithSummary("Providers of one service near a place, each priced for the same scope. 'scope' is a JSON object of answers by field key.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/services/compare", async Task<Ok<ServiceComparisonResponse>> (
                string? serviceIds, string? location, string? scope, IDiscoveryManager manager, CancellationToken ct) =>
            {
                var result = await manager.CompareAsync(ParseIds(serviceIds), location, ParseScope(scope), ct);
                return TypedResults.Ok(new ServiceComparisonResponse(ToResponse(result.Scope), ToResponse(result.Place), result.Currency,
                    [.. result.Offers.Select(ToResponse)]));
            })
            .WithName("CompareServices")
            .WithSummary("Up to three services of one kind, side by side for the same scope. 'serviceIds' is comma-separated.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/services/{serviceId:guid}/price", async Task<Ok<ServicePriceResponse>> (
                Guid serviceId, ServicePriceRequest request, IDiscoveryManager manager, CancellationToken ct) =>
            {
                var result = await manager.PriceServiceAsync(serviceId, request.Location, request.Inputs, request.AddOns, ct);
                return TypedResults.Ok(new ServicePriceResponse(ToResponse(result.Scope), ToResponse(result.Place), result.Currency,
                    ToResponse(result.Offers[0])));
            })
            .WithName("PriceService").WithSummary("Prices one service for a scope and add-ons. Nothing is saved.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/quotes", async Task<Created<QuoteResponse>> (CreateQuoteRequest request, IDiscoveryManager manager, CancellationToken ct) =>
            {
                var quote = await manager.CreateQuoteAsync(request.ServiceId, request.Location, request.Inputs, request.AddOns, ct);
                return TypedResults.Created($"/v1/quotes/{quote.Quote.Id}", ToResponse(quote));
            })
            .WithName("CreateQuote").WithSummary("Validates the scope and freezes the price as a quote that expires.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/quotes/{quoteId:guid}", async Task<Ok<QuoteResponse>> (Guid quoteId, IDiscoveryManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetQuoteAsync(quoteId, ct))))
            .WithName("GetQuote").ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static IReadOnlyDictionary<string, JsonElement>? ParseScope(string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope)) return null;
        try
        {
            using var document = JsonDocument.Parse(scope);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
                return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        }
        catch (JsonException)
        {
            // reported below
        }
        throw Errors.Invalid("scope", "Send the answers as a JSON object, for example {\"bedrooms\":2}.");
    }

    private static IReadOnlyList<Guid> ParseIds(string? serviceIds)
    {
        var ids = new List<Guid>();
        foreach (var part in (serviceIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            ids.Add(Guid.TryParse(part, out var id) ? id : throw Errors.Invalid("serviceIds", "Send service ids separated by commas."));
        return ids;
    }

    private static PlaceResponse ToResponse(PlaceRef place) => new(place.City, place.Region, place.PostalCode);

    private static OfferScopeResponse ToResponse(OfferScope scope) =>
        new(scope.CategorySlug, scope.CategoryName, scope.SchemaVersion,
            [.. scope.Answers.Select(a => new ScopeAnswerResponse(a.Key, a.Label, a.Value, a.DisplayValue))]);

    private static ServiceOfferResponse ToResponse(SearchOffer offer)
    {
        var (service, provider) = (offer.Service, offer.Provider);
        return new ServiceOfferResponse(service.ServiceId, service.Name, service.Description, service.DurationMinutes, service.Pricing,
            service.Price is { } price
                ? new PriceBreakdownResponse(price.Currency, [.. price.Lines.Select(l => new PriceLineResponse(l.Code, l.Label, l.Amount))],
                    price.Subtotal, price.MinimumApplied, price.Total)
                : null,
            service.PriceVersion, [.. service.AddOns.Select(a => new PublicAddOnResponse(a.Key, a.Label, a.Amount))], service.SelectedAddOns,
            new OfferProviderResponse(provider.Id, provider.Slug, provider.DisplayName, provider.TypeKey, provider.TypeName, provider.IsVerified,
                provider.City, provider.Region, (int)Math.Round(provider.DistanceMeters), provider.InsideServiceArea));
    }

    private static QuoteResponse ToResponse(QuoteView view)
    {
        var q = view.Quote;
        return new QuoteResponse(q.Id, q.ServiceId, q.ServiceName, q.ProviderName, view.ProviderSlug, q.CategoryName, q.DurationMinutes,
            [.. q.Scope.Select(a => new ScopeAnswerResponse(a.Key, a.Label, a.Value, a.DisplayValue))], q.AddOns,
            [.. q.Lines.Select(l => new PriceLineResponse(l.Code, l.Label, l.Amount))],
            q.Currency, q.Subtotal, q.MinimumApplied, q.TaxAmount, q.Total, q.PriceVersion,
            new PlaceResponse(q.City, q.Region, q.PostalCode), q.CreatedAtUtc, q.ExpiresAtUtc, view.IsExpired, q.SourceOfferId is not null);
    }
}
