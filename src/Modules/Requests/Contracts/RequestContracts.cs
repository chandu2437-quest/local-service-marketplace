using Marketplace.Modules.Requests.BusinessObjects;

namespace Marketplace.Modules.Requests.Contracts;

/// <param name="Location">A ZIP code or city. Providers see this area, never an address.</param>
/// <param name="BudgetMin">Optional, in minor units (cents).</param>
/// <param name="BudgetMax">Optional, in minor units (cents).</param>
public sealed record CreateRequestRequest(Guid? CategoryId, string? Description, string? Location, DateOnly? PreferredDate, long? BudgetMin, long? BudgetMax);

/// <param name="ServiceId">One of the provider's published services in the request's category.</param>
/// <param name="Amount">The whole price, in minor units (cents).</param>
/// <param name="DurationMinutes">How long the job takes; the service's usual duration when omitted.</param>
public sealed record SubmitOfferRequest(
    Guid? ProviderId, Guid? ServiceId, long? Amount, int? DurationMinutes, string? Included, string? Exclusions, DateTimeOffset? ValidUntilUtc);

/// <param name="QuoteId">The frozen price to book with (<c>/checkout/{quoteId}</c>); only on the accepted offer.</param>
public sealed record OfferResponse(
    Guid Id, Guid RequestId, Guid ProviderId, string ProviderName, string? ProviderSlug, Guid ServiceId, string ServiceName,
    long Amount, string Currency, int DurationMinutes, string Included, string? Exclusions,
    DateTimeOffset ValidUntilUtc, OfferStatus Status, DateTimeOffset CreatedAtUtc, Guid? QuoteId);

public sealed record RequestResponse(
    Guid Id, string Reference, RequestStatus Status, Guid CategoryId, string CategoryName, string Description,
    string PostalCode, string City, string Region, DateOnly? PreferredDate, long? BudgetMin, long? BudgetMax, string Currency,
    DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, int InvitedProviders, bool CanWithdraw, IReadOnlyList<OfferResponse> Offers);

public sealed record OfferableServiceResponse(Guid Id, string Name, int DurationMinutes);

public sealed record OwnOfferResponse(
    Guid Id, Guid ServiceId, string ServiceName, long Amount, string Currency, int DurationMinutes, string Included, string? Exclusions,
    DateTimeOffset ValidUntilUtc, OfferStatus Status, DateTimeOffset CreatedAtUtc);

/// <summary>A request as an invited provider sees it. It never says who asked.</summary>
public sealed record OpportunityResponse(
    Guid RequestId, string Reference, RequestStatus Status, string CategoryName, string Description,
    string PostalCode, string City, string Region, DateOnly? PreferredDate, long? BudgetMin, long? BudgetMax, string Currency,
    DateTimeOffset InvitedAtUtc, DateTimeOffset RespondByUtc, bool Dismissed, bool CanOffer,
    OwnOfferResponse? Offer, IReadOnlyList<OfferableServiceResponse> Services);
