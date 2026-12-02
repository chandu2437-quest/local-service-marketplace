using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.Contracts;
using Marketplace.Modules.Catalog.Managers;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Catalog.Endpoints;

internal static class CatalogEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/categories", async Task<Ok<IReadOnlyList<CategoryResponse>>> (ICatalogManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<CategoryResponse>>([.. (await manager.ListCategoriesAsync(ct)).Select(ToResponse)]))
            .WithName("ListCategories").WithTags("Catalog");

        endpoints.MapGet("/categories/{slug}", async Task<Ok<CategoryDetailsResponse>> (
                string slug, ICatalogManager manager, IPricingManager pricing, CancellationToken ct) =>
            {
                var details = await manager.GetCategoryAsync(slug, ct);
                return TypedResults.Ok(new CategoryDetailsResponse(ToResponse(details.Category),
                    details.CurrentSchema is null ? null : ToResponse(details.CurrentSchema), pricing.Currency));
            })
            .WithName("GetCategory").WithTags("Catalog").ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet("/pricing-models", async Task<Ok<IReadOnlyList<PricingModelResponse>>> (ICatalogManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<PricingModelResponse>>([.. (await manager.ListPricingModelsAsync(ct))
                .Select(m => new PricingModelResponse(m.Key, m.Name, m.Description, m.RequiresQuote))]))
            .WithName("ListPricingModels").WithTags("Catalog");

        var admin = endpoints.MapGroup("/admin/categories").WithTags("Admin").RequireAuthorization(Policies.PlatformAdmin);

        admin.MapPost("", async Task<Created<CategoryResponse>> (CreateCategoryRequest request, ICatalogManager manager, CancellationToken ct) =>
            {
                var category = await manager.CreateCategoryAsync(new NewCategory(request.Name, request.Slug, request.Description,
                    request.ParentId, request.Status, request.Synonyms, request.SortOrder), ct);
                return TypedResults.Created($"/v1/categories/{category.Slug}", ToResponse(category));
            })
            .WithName("AdminCreateCategory")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapPost("/{categoryId:guid}/schemas", async Task<Created<ServiceSchemaResponse>> (
                Guid categoryId, PublishServiceSchemaRequest request, ICatalogManager manager, CancellationToken ct) =>
            {
                var schema = await manager.PublishSchemaAsync(categoryId, new NewServiceSchema(request.PricingModelKey, request.InputSchema), ct);
                return TypedResults.Created((string?)null, ToResponse(schema));
            })
            .WithName("AdminPublishServiceSchema")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    public static void MapServices(IEndpointRouteBuilder endpoints)
    {
        // ---- Public storefront menu ------------------------------------------------------
        endpoints.MapGet("/providers/{slug}/services", async Task<Ok<IReadOnlyList<PublicServiceResponse>>> (
                string slug, IServiceManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<PublicServiceResponse>>([.. (await manager.ListPublicAsync(slug, ct)).Select(ToResponse)]))
            .WithName("ListProviderPublicServices").WithTags("Providers").ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet("/services/{serviceId:guid}", async Task<Ok<PublicServiceDetailsResponse>> (
                Guid serviceId, IServiceManager manager, CancellationToken ct) =>
            {
                var (service, provider) = await manager.GetPublicAsync(serviceId, ct);
                return TypedResults.Ok(new PublicServiceDetailsResponse(ToResponse(service), provider.Slug, provider.DisplayName));
            })
            .WithName("GetPublicService").WithTags("Discovery").ProducesProblem(StatusCodes.Status404NotFound);

        // ---- Provider portal -------------------------------------------------------------
        var portal = endpoints.MapGroup("/provider").WithTags("Provider portal").RequireAuthorization();

        portal.MapGet("/organizations/{providerId:guid}/services", async Task<Ok<IReadOnlyList<ServiceSummaryResponse>>> (
                Guid providerId, IServiceManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<ServiceSummaryResponse>>([.. (await manager.ListForProviderAsync(providerId, ct)).Select(ToResponse)]))
            .WithName("ListProviderServices").ProducesProblem(StatusCodes.Status403Forbidden);

        portal.MapPost("/organizations/{providerId:guid}/services", async Task<Created<ServiceDetailsResponse>> (
                Guid providerId, SaveServiceRequest request, IServiceManager manager, CancellationToken ct) =>
            {
                var service = await manager.CreateAsync(providerId, ToDraft(request), ct);
                return TypedResults.Created($"/v1/provider/services/{service.Summary.Id}", ToResponse(service));
            })
            .WithName("CreateService")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapGet("/services/{serviceId:guid}", async Task<Ok<ServiceDetailsResponse>> (
                Guid serviceId, IServiceManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.GetAsync(serviceId, ct))))
            .WithName("GetService").ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);

        portal.MapPut("/services/{serviceId:guid}", async Task<Ok<ServiceDetailsResponse>> (
                Guid serviceId, SaveServiceRequest request, IServiceManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.UpdateAsync(serviceId, ToDraft(request), request.RowVersion, ct))))
            .WithName("UpdateService")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapPost("/services/{serviceId:guid}/publish", async Task<Ok<ServiceDetailsResponse>> (
                Guid serviceId, IServiceManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SetStatusAsync(serviceId, ServiceStatus.Published, ct))))
            .WithName("PublishService").ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict);

        portal.MapPost("/services/{serviceId:guid}/archive", async Task<Ok<ServiceDetailsResponse>> (
                Guid serviceId, IServiceManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SetStatusAsync(serviceId, ServiceStatus.Archived, ct))))
            .WithName("ArchiveService").ProducesProblem(StatusCodes.Status403Forbidden);

        portal.MapPost("/services/{serviceId:guid}/price-preview", async Task<Ok<PriceBreakdownResponse>> (
                Guid serviceId, PricePreviewRequest request, IServiceManager manager, CancellationToken ct) =>
            {
                var price = await manager.PreviewPriceAsync(serviceId, request.Inputs, request.AddOns, ct);
                return TypedResults.Ok(new PriceBreakdownResponse(price.Currency,
                    [.. price.Lines.Select(l => new PriceLineResponse(l.Code, l.Label, l.Amount))],
                    price.Subtotal, price.MinimumApplied, price.Total));
            })
            .WithName("PreviewServicePrice")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static PublicServiceResponse ToResponse(PublicService s) =>
        new(s.Id, s.CategorySlug, s.CategoryName, s.Name, s.Description, s.DurationMinutes, s.PricingModelKey, s.RequiresQuote,
            s.StartingAmount, s.Currency, s.InputSchema, [.. s.AddOns.Select(a => new PublicAddOnResponse(a.Key, a.Label, a.Amount))]);

    private static ServiceDraft ToDraft(SaveServiceRequest r) => new(r.CategoryId, r.Name, r.Description, r.DurationMinutes, r.PriceRules);

    private static ServiceSummaryResponse ToResponse(ServiceSummary s) =>
        new(s.Id, s.ProviderId, s.CategoryId, s.CategoryName, s.Name, s.Status, s.PricingModelKey, s.RequiresQuote,
            s.DurationMinutes, s.StartingAmount, s.Currency);

    private static ServiceDetailsResponse ToResponse(ServiceDetails d) =>
        new(ToResponse(d.Summary), d.Description, d.SchemaVersion, d.InputSchema, d.PriceRules, d.PriceVersion, d.RowVersion);

    private static CategoryResponse ToResponse(CategorySummary c) =>
        new(c.Id, c.ParentId, c.Slug, c.Name, c.Description, c.Status, c.Synonyms, c.CurrentSchemaVersion, c.PricingModelKey, c.ActiveProviderCount);

    private static ServiceSchemaResponse ToResponse(ServiceSchemaInfo s) =>
        new(s.Id, s.Version, s.PricingModelKey, s.InputSchema, s.PublishedAtUtc);
}
