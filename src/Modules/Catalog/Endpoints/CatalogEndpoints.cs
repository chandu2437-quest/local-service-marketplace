using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.Contracts;
using Marketplace.Modules.Catalog.Managers;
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
                string slug, ICatalogManager manager, CancellationToken ct) =>
            {
                var details = await manager.GetCategoryAsync(slug, ct);
                return TypedResults.Ok(new CategoryDetailsResponse(ToResponse(details.Category),
                    details.CurrentSchema is null ? null : ToResponse(details.CurrentSchema)));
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

    private static CategoryResponse ToResponse(CategorySummary c) =>
        new(c.Id, c.ParentId, c.Slug, c.Name, c.Description, c.Status, c.Synonyms, c.CurrentSchemaVersion, c.PricingModelKey);

    private static ServiceSchemaResponse ToResponse(ServiceSchemaInfo s) =>
        new(s.Id, s.Version, s.PricingModelKey, s.InputSchema, s.PublishedAtUtc);
}
