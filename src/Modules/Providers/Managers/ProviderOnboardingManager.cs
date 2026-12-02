using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.DataAccess;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.Modules.Providers.ExternalServices;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using NetTopologySuite.Geometries;

namespace Marketplace.Modules.Providers.Managers;

/// <summary>Everything between creating a provider and it being publicly listed, plus admin review.</summary>
public interface IProviderOnboardingManager
{
    Task<ProviderOnboarding> GetAsync(Guid providerId, CancellationToken cancellationToken);
    Task<ProviderOnboarding> SetServiceAreaAsync(Guid providerId, ServiceAreaChange change, CancellationToken cancellationToken);
    Task<ProviderOnboarding> SaveVerificationAsync(Guid providerId, VerificationSubmission submission, CancellationToken cancellationToken);
    Task<string> ChangeSlugAsync(Guid providerId, string? slug, CancellationToken cancellationToken);
    Task<ProviderOnboarding> SubmitForReviewAsync(Guid providerId, CancellationToken cancellationToken);

    Task<ProviderOnboarding> ReviewAsync(Guid providerId, ReviewDecision decision, string? reason, CancellationToken cancellationToken);
    Task<ProviderOnboarding> SetSuspendedAsync(Guid providerId, bool suspended, string? reason, CancellationToken cancellationToken);
}

internal sealed class ProviderOnboardingManager(
    IProviderStore store, IServiceCatalog serviceCatalog, IGeocoder geocoder, ICurrentActor actor, IAuditLog audit, TimeProvider clock)
    : IProviderOnboardingManager
{
    // ---- Provider side ---------------------------------------------------------------------

    public async Task<ProviderOnboarding> GetAsync(Guid providerId, CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!actor.HasProviderRole(providerId, ProviderRole.Owner) && !actor.CanReadAllTenants) throw Errors.Forbidden();
        return await BuildAsync(await FindProviderAsync(providerId, cancellationToken), cancellationToken);
    }

    public async Task<ProviderOnboarding> SetServiceAreaAsync(Guid providerId, ServiceAreaChange change, CancellationToken cancellationToken)
    {
        RequireOwner(providerId);
        var errors = new ValidationErrors().Required("postalCode", change.PostalCode, 20);
        if (change.ServiceRadiusKm is < ProviderRules.MinServiceRadiusKm or > ProviderRules.MaxServiceRadiusKm)
            errors.Add("serviceRadiusKm", $"Must be between {ProviderRules.MinServiceRadiusKm} and {ProviderRules.MaxServiceRadiusKm} km.");
        errors.ThrowIfAny();

        var provider = await FindProviderAsync(providerId, cancellationToken);
        var place = await geocoder.FindPostalCodeAsync(ProviderLocator.CountryCode, change.PostalCode!, cancellationToken)
                    ?? throw Errors.Invalid("postalCode", "We don't serve this ZIP code yet. The pilot covers Irving and nearby Dallas-Fort Worth.");

        var location = await store.FindPrimaryLocationAsync(providerId, cancellationToken);
        if (location is null)
        {
            location = new ProviderLocation { Id = Guid.CreateVersion7(), ProviderId = providerId, IsPrimary = true };
            store.AddLocation(location);
        }
        location.City = place.City;
        location.Region = place.Region;
        location.PostalCode = place.PostalCode;
        location.CountryCode = place.CountryCode;
        location.Position = new Point(place.Longitude, place.Latitude) { SRID = 4326 };
        location.ServiceRadiusMeters = change.ServiceRadiusKm * 1000;
        provider.UpdatedAtUtc = clock.GetUtcNow();
        audit.Record("provider.service_area_set", "Provider", providerId.ToString(), data: new { place.PostalCode, change.ServiceRadiusKm });
        await store.SaveAsync(cancellationToken);
        return await BuildAsync(provider, cancellationToken);
    }

    public async Task<ProviderOnboarding> SaveVerificationAsync(Guid providerId, VerificationSubmission submission, CancellationToken cancellationToken)
    {
        RequireOwner(providerId);
        new ValidationErrors()
            .Required("legalName", submission.LegalName, 200)
            .Optional("licenseNumber", submission.LicenseNumber, 100)
            .Optional("insuranceReference", submission.InsuranceReference, 100)
            .ThrowIfAny();

        var provider = await FindProviderAsync(providerId, cancellationToken);
        if (provider.Status != ProviderStatus.Draft)
            throw Errors.Conflict("Verification details can only be changed before review. Contact support to update them.");

        var verification = await FindVerificationAsync(providerId, cancellationToken);
        verification.LegalName = submission.LegalName!.Trim();
        verification.LicenseNumber = Clean(submission.LicenseNumber);
        verification.InsuranceReference = Clean(submission.InsuranceReference);
        // Never log the details themselves: they are private verification data.
        audit.Record("provider.verification_saved", "Provider", providerId.ToString());
        await store.SaveAsync(cancellationToken);
        return await BuildAsync(provider, cancellationToken);
    }

    public async Task<string> ChangeSlugAsync(Guid providerId, string? slug, CancellationToken cancellationToken)
    {
        RequireOwner(providerId);
        var requested = slug?.Trim() ?? "";
        if (!Slug.IsValid(requested) || requested.Length < 3)
            throw Errors.Invalid("slug", "Use 3 or more lower-case letters, digits and single hyphens.");

        var provider = await FindProviderAsync(providerId, cancellationToken);
        if (provider.Slug == requested) return requested;

        var history = await store.FindSlugHistoryAsync(requested, cancellationToken);
        if (history is { } own && own.ProviderId == providerId) store.RemoveSlugHistory(own); // taking an old address back
        else if (history is not null || await store.FindBySlugAsync(requested, cancellationToken) is not null)
            throw Errors.Conflict("That storefront address is already taken.");

        var now = clock.GetUtcNow();
        store.AddSlugHistory(new ProviderSlugHistory { Slug = provider.Slug, ProviderId = providerId, RetiredAtUtc = now });
        audit.Record("provider.slug_changed", "Provider", providerId.ToString(), data: new { from = provider.Slug, to = requested });
        provider.Slug = requested;
        provider.UpdatedAtUtc = now;
        await store.SaveAsync(cancellationToken);
        return requested;
    }

    public async Task<ProviderOnboarding> SubmitForReviewAsync(Guid providerId, CancellationToken cancellationToken)
    {
        RequireOwner(providerId);
        var provider = await FindProviderAsync(providerId, cancellationToken);
        if (provider.Status != ProviderStatus.Draft)
            throw Errors.Conflict(provider.Status == ProviderStatus.PendingReview
                ? "This business is already waiting for review."
                : "This business has already been reviewed.");

        var onboarding = await BuildAsync(provider, cancellationToken);
        var missing = onboarding.Steps.Where(step => !step.Done).ToDictionary(step => step.Key, step => new[] { step.Title });
        if (missing.Count > 0)
            throw new MarketplaceException(409, ProviderRules.OnboardingIncompleteCode, "Finish every step before submitting for review.", missing);

        var now = clock.GetUtcNow();
        var verification = await FindVerificationAsync(providerId, cancellationToken);
        verification.Status = VerificationStatus.Pending;
        verification.SubmittedAtUtc = now;
        provider.Status = ProviderStatus.PendingReview;
        provider.UpdatedAtUtc = now;
        audit.Record("provider.submitted_for_review", "Provider", providerId.ToString());
        await store.SaveAsync(cancellationToken);
        return await BuildAsync(provider, cancellationToken);
    }

    // ---- Admin side ------------------------------------------------------------------------

    public async Task<ProviderOnboarding> ReviewAsync(Guid providerId, ReviewDecision decision, string? reason, CancellationToken cancellationToken)
    {
        var reviewerId = RequireAdmin(reason);
        if (!Enum.IsDefined(decision)) throw Errors.Invalid("decision", "Choose approve or reject.");
        var provider = await FindProviderAsync(providerId, cancellationToken);
        if (provider.Status != ProviderStatus.PendingReview) throw Errors.Conflict("This provider is not waiting for review.");

        var approved = decision == ReviewDecision.Approve;
        var now = clock.GetUtcNow();
        var verification = await FindVerificationAsync(providerId, cancellationToken);
        verification.Status = approved ? VerificationStatus.Approved : VerificationStatus.Rejected;
        verification.ReviewedByUserId = reviewerId;
        verification.ReviewReason = reason!.Trim();
        verification.ReviewedAtUtc = now;
        // A rejected provider returns to draft so the owner can fix things and resubmit.
        provider.Status = approved ? ProviderStatus.Active : ProviderStatus.Draft;
        provider.UpdatedAtUtc = now;
        audit.Record(approved ? "provider.approved" : "provider.rejected", "Provider", providerId.ToString(), reason.Trim());
        await store.SaveAsync(cancellationToken);
        return await BuildAsync(provider, cancellationToken);
    }

    public async Task<ProviderOnboarding> SetSuspendedAsync(Guid providerId, bool suspended, string? reason, CancellationToken cancellationToken)
    {
        RequireAdmin(reason);
        var provider = await FindProviderAsync(providerId, cancellationToken);
        var expected = suspended ? ProviderStatus.Active : ProviderStatus.Suspended;
        if (provider.Status != expected)
            throw Errors.Conflict(suspended ? "Only an active provider can be suspended." : "This provider is not suspended.");

        // Suspension hides the listing; nothing is deleted, so financial and audit records stay intact.
        provider.Status = suspended ? ProviderStatus.Suspended : ProviderStatus.Active;
        provider.UpdatedAtUtc = clock.GetUtcNow();
        audit.Record(suspended ? "provider.suspended" : "provider.reinstated", "Provider", providerId.ToString(), reason!.Trim());
        await store.SaveAsync(cancellationToken);
        return await BuildAsync(provider, cancellationToken);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private async Task<ProviderOnboarding> BuildAsync(Provider provider, CancellationToken cancellationToken)
    {
        var verification = await store.FindVerificationAsync(provider.Id, cancellationToken);
        var location = await store.FindPrimaryLocationAsync(provider.Id, cancellationToken);
        var published = await serviceCatalog.CountPublishedServicesAsync(provider.Id, cancellationToken);
        return new ProviderOnboarding(provider.Id, provider.Status, verification?.Status ?? VerificationStatus.NotSubmitted,
            verification?.ReviewReason,
            ProviderRules.OnboardingSteps(provider.About, location is not null, verification?.LegalName, published),
            location is null ? null : new ServiceArea(location.City, location.Region, location.PostalCode, location.CountryCode, location.ServiceRadiusMeters));
    }

    private async Task<Provider> FindProviderAsync(Guid providerId, CancellationToken cancellationToken) =>
        await store.FindAsync(providerId, cancellationToken) ?? throw Errors.NotFound("Provider not found.");

    private async Task<ProviderVerification> FindVerificationAsync(Guid providerId, CancellationToken cancellationToken) =>
        await store.FindVerificationAsync(providerId, cancellationToken, tracked: true)
        ?? throw new InvalidOperationException($"Provider {providerId} has no verification record.");

    private void RequireOwner(Guid providerId)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!actor.HasProviderRole(providerId, ProviderRole.Owner) && !actor.CanWriteAllTenants) throw Errors.Forbidden();
    }

    /// <summary>Review actions need an administrator and a recorded reason.</summary>
    private Guid RequireAdmin(string? reason)
    {
        if (actor.PlatformRole != PlatformRole.Admin) throw Errors.Forbidden();
        new ValidationErrors().Required("reason", reason, 1000).ThrowIfAny();
        return actor.UserId!.Value;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
