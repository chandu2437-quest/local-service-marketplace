using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.Contracts;
using Marketplace.Modules.Providers.Managers;
using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Providers.Endpoints;

internal static class ProviderEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // ---- Public ----------------------------------------------------------------------
        endpoints.MapGet("/provider-types", async Task<Ok<IReadOnlyList<ProviderTypeResponse>>> (
                IProviderManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<ProviderTypeResponse>>([.. (await manager.ListTypesAsync(ct))
                .Select(t => new ProviderTypeResponse(t.Key, t.Name, t.Description, t.MaxMembers))]))
            .WithName("ListProviderTypes").WithTags("Providers");

        endpoints.MapGet("/providers/{slug}", async Task<Ok<ProviderPublicProfileResponse>> (
                string slug, IProviderManager manager, CancellationToken ct) =>
            {
                var p = await manager.GetPublicProfileAsync(slug, ct);
                return TypedResults.Ok(new ProviderPublicProfileResponse(p.Id, p.Slug, p.DisplayName, p.About, p.TypeKey,
                    p.TypeName, p.IsVerified,
                    [.. p.ServiceAreas.Select(a => new ServiceAreaResponse(a.City, a.Region, a.PostalCode, a.CountryCode, a.ServiceRadiusMeters))]));
            })
            .WithName("GetProviderPublicProfile").WithTags("Providers").ProducesProblem(StatusCodes.Status404NotFound);

        // ---- Provider portal (members only) ---------------------------------------------
        var portal = endpoints.MapGroup("/provider/organizations").WithTags("Provider portal").RequireAuthorization();

        portal.MapGet("", async Task<Ok<IReadOnlyList<ProviderSummaryResponse>>> (IProviderManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<ProviderSummaryResponse>>([.. (await manager.ListMineAsync(ct))
                .Select(p => new ProviderSummaryResponse(p.Id, p.Slug, p.DisplayName, p.TypeKey, p.Status, p.MyRole))]))
            .WithName("ListMyProviders");

        portal.MapPost("", async Task<Created<ProviderWorkspaceResponse>> (
                CreateProviderRequest request, IProviderManager manager, CancellationToken ct) =>
            {
                var workspace = await manager.CreateAsync(new NewProvider(request.TypeKey, request.DisplayName, request.TimeZoneId), ct);
                return TypedResults.Created($"/v1/provider/organizations/{workspace.Id}", ToResponse(workspace));
            })
            .WithName("CreateProvider").ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapGet("/{providerId:guid}", async Task<Ok<ProviderWorkspaceResponse>> (
                Guid providerId, IProviderManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.GetWorkspaceAsync(providerId, ct))))
            .WithName("GetProviderWorkspace")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);

        portal.MapPut("/{providerId:guid}", async Task<Ok<ProviderWorkspaceResponse>> (
                Guid providerId, UpdateProviderProfileRequest request, IProviderManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.UpdateProfileAsync(providerId,
                new ProviderProfileChanges(request.DisplayName, request.About, request.TimeZoneId, request.RowVersion), ct))))
            .WithName("UpdateProviderProfile")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapGet("/{providerId:guid}/members", async Task<Ok<IReadOnlyList<ProviderMemberResponse>>> (
                Guid providerId, IMembershipManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<ProviderMemberResponse>>([.. (await manager.ListAsync(providerId, ct)).Select(ToResponse)]))
            .WithName("ListProviderMembers").ProducesProblem(StatusCodes.Status403Forbidden);

        portal.MapPost("/{providerId:guid}/members", async Task<Created<ProviderMemberResponse>> (
                Guid providerId, AddProviderMemberRequest request, IMembershipManager manager, CancellationToken ct) =>
            {
                var member = await manager.AddAsync(providerId, request.Email, request.Role, ct);
                return TypedResults.Created($"/v1/provider/organizations/{providerId}/members/{member.UserId}", ToResponse(member));
            })
            .WithName("AddProviderMember")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapDelete("/{providerId:guid}/members/{userId:guid}", async Task<NoContent> (
                Guid providerId, Guid userId, IMembershipManager manager, CancellationToken ct) =>
            {
                await manager.RemoveAsync(providerId, userId, ct);
                return TypedResults.NoContent();
            })
            .WithName("RemoveProviderMember")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict);

        // ---- Onboarding (owners) ---------------------------------------------------------
        portal.MapGet("/{providerId:guid}/onboarding", async Task<Ok<ProviderOnboardingResponse>> (
                Guid providerId, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.GetAsync(providerId, ct))))
            .WithName("GetProviderOnboarding").ProducesProblem(StatusCodes.Status403Forbidden);

        portal.MapPut("/{providerId:guid}/service-area", async Task<Ok<ProviderOnboardingResponse>> (
                Guid providerId, SetServiceAreaRequest request, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SetServiceAreaAsync(providerId,
                new ServiceAreaChange(request.PostalCode, request.ServiceRadiusKm), ct))))
            .WithName("SetProviderServiceArea")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapPut("/{providerId:guid}/verification", async Task<Ok<ProviderOnboardingResponse>> (
                Guid providerId, SaveVerificationRequest request, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SaveVerificationAsync(providerId,
                new VerificationSubmission(request.LegalName, request.LicenseNumber, request.InsuranceReference), ct))))
            .WithName("SaveProviderVerification")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapPut("/{providerId:guid}/slug", async Task<Ok<SlugResponse>> (
                Guid providerId, ChangeSlugRequest request, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(new SlugResponse(await manager.ChangeSlugAsync(providerId, request.Slug, ct))))
            .WithName("ChangeProviderSlug")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapPost("/{providerId:guid}/submit", async Task<Ok<ProviderOnboardingResponse>> (
                Guid providerId, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SubmitForReviewAsync(providerId, ct))))
            .WithName("SubmitProviderForReview")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict);

        // ---- Admin review ----------------------------------------------------------------
        var review = endpoints.MapGroup("/admin/providers/{providerId:guid}").WithTags("Admin");

        review.MapGet("", async Task<Ok<ProviderWorkspaceResponse>> (Guid providerId, IProviderManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.GetWorkspaceAsync(providerId, ct))))
            .WithName("AdminGetProvider").RequireAuthorization(Policies.PlatformStaff).ProducesProblem(StatusCodes.Status404NotFound);

        review.MapPost("/review", async Task<Ok<ProviderOnboardingResponse>> (
                Guid providerId, ReviewProviderRequest request, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.ReviewAsync(providerId, request.Decision, request.Reason, ct))))
            .WithName("AdminReviewProvider").RequireAuthorization(Policies.PlatformAdmin)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        review.MapPost("/suspend", async Task<Ok<ProviderOnboardingResponse>> (
                Guid providerId, ReasonRequest request, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SetSuspendedAsync(providerId, suspended: true, request.Reason, ct))))
            .WithName("AdminSuspendProvider").RequireAuthorization(Policies.PlatformAdmin)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        review.MapPost("/reinstate", async Task<Ok<ProviderOnboardingResponse>> (
                Guid providerId, ReasonRequest request, IProviderOnboardingManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SetSuspendedAsync(providerId, suspended: false, request.Reason, ct))))
            .WithName("AdminReinstateProvider").RequireAuthorization(Policies.PlatformAdmin)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // ---- Admin -----------------------------------------------------------------------
        endpoints.MapGet("/admin/providers", async Task<Ok<IReadOnlyList<ProviderAdminSummaryResponse>>> (
                ProviderStatus? status, string? search, int? limit, IProviderManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<ProviderAdminSummaryResponse>>([.. (await manager.ListForAdminAsync(status, search, limit, ct))
                .Select(p => new ProviderAdminSummaryResponse(p.Id, p.Slug, p.DisplayName, p.TypeKey, p.Status, p.VerificationStatus, p.CreatedAtUtc))]))
            .WithName("AdminListProviders").WithTags("Admin").RequireAuthorization(Policies.PlatformStaff);
    }

    private static ProviderOnboardingResponse ToResponse(ProviderOnboarding o) =>
        new(o.ProviderId, o.Status, o.VerificationStatus, o.ReviewReason,
            [.. o.Steps.Select(step => new OnboardingStepResponse(step.Key, step.Title, step.Done))],
            o.ServiceArea is null
                ? null
                : new ServiceAreaResponse(o.ServiceArea.City, o.ServiceArea.Region, o.ServiceArea.PostalCode, o.ServiceArea.CountryCode, o.ServiceArea.ServiceRadiusMeters),
            o.IsComplete, o.CanSubmit);

    private static ProviderWorkspaceResponse ToResponse(ProviderWorkspace w) =>
        new(w.Id, w.Slug, w.DisplayName, w.About, w.TypeKey, w.Status, w.TimeZoneId, w.MyRole, w.RowVersion,
            w.Verification is null
                ? null
                : new VerificationResponse(w.Verification.Status, w.Verification.LegalName, w.Verification.LicenseNumber,
                    w.Verification.InsuranceReference, w.Verification.SubmittedAtUtc, w.Verification.ReviewReason, w.Verification.ReviewedAtUtc));

    private static ProviderMemberResponse ToResponse(ProviderMember m) =>
        new(m.UserId, m.Email, m.DisplayName, m.Role, m.JoinedAtUtc);
}
