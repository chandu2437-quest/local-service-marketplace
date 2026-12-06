using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Requests.BusinessObjects;

/// <summary>Open → Matched → OffersReceived → Accepted → Booked; or Withdrawn / Expired.</summary>
public enum RequestStatus
{
    /// <summary>Published; no provider has been invited yet.</summary>
    Open = 0,
    /// <summary>Providers were invited; none has answered.</summary>
    Matched = 1,
    OffersReceived = 2,
    /// <summary>The consumer accepted one offer and has still to book it.</summary>
    Accepted = 3,
    /// <summary>The accepted offer became a confirmed booking.</summary>
    Booked = 4,
    Withdrawn = 5,
    Expired = 6,
}

public enum OfferStatus
{
    Sent = 0,
    Accepted = 1,
    /// <summary>The consumer said no.</summary>
    Declined = 2,
    /// <summary>The provider took it back.</summary>
    Withdrawn = 3,
    Expired = 4,
    /// <summary>The request ended another way: another offer was booked, or the request was withdrawn or expired.</summary>
    Closed = 5,
}

public enum MatchStatus
{
    Invited = 0,
    /// <summary>The provider is not interested.</summary>
    Dismissed = 1,
}

public sealed record NewRequest(Guid? CategoryId, string? Description, string? Location, DateOnly? PreferredDate, long? BudgetMin, long? BudgetMax);

public sealed record NewOffer(Guid? ServiceId, long? Amount, int? DurationMinutes, string? Included, string? Exclusions, DateTimeOffset? ValidUntilUtc);

/// <summary>An offer as the consumer who asked sees it.</summary>
/// <param name="ProviderSlug">The provider's storefront; null when it is no longer public.</param>
/// <param name="QuoteId">The frozen price to book with; only while this offer is the accepted one.</param>
public sealed record OfferView(
    Guid Id, Guid RequestId, Guid ProviderId, string ProviderName, string? ProviderSlug, Guid ServiceId, string ServiceName,
    long Amount, string Currency, int DurationMinutes, string Included, string? Exclusions,
    DateTimeOffset ValidUntilUtc, OfferStatus Status, DateTimeOffset CreatedAtUtc, Guid? QuoteId);

/// <summary>A request as the consumer who made it (or platform staff) sees it.</summary>
/// <param name="InvitedProviders">How many providers were asked; who they are is not shown until they offer.</param>
public sealed record RequestView(
    Guid Id, string Reference, RequestStatus Status, Guid CategoryId, string CategoryName, string Description,
    string PostalCode, string City, string Region, DateOnly? PreferredDate, long? BudgetMin, long? BudgetMax, string Currency,
    DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, int InvitedProviders, bool CanWithdraw, IReadOnlyList<OfferView> Offers);

/// <summary>One of the provider's own services that fits a request.</summary>
public sealed record OfferableService(Guid Id, string Name, int DurationMinutes);

/// <summary>The provider's own offer on a request.</summary>
public sealed record OwnOfferView(
    Guid Id, Guid ServiceId, string ServiceName, long Amount, string Currency, int DurationMinutes, string Included, string? Exclusions,
    DateTimeOffset ValidUntilUtc, OfferStatus Status, DateTimeOffset CreatedAtUtc);

/// <summary>
/// A request as an invited provider sees it: what is wanted and roughly where. Never who
/// asked, their contact details or an address.
/// </summary>
/// <param name="CanOffer">Whether an offer can be sent now.</param>
/// <param name="Services">The provider's published services in the request's category.</param>
public sealed record OpportunityView(
    Guid RequestId, string Reference, RequestStatus Status, string CategoryName, string Description,
    string PostalCode, string City, string Region, DateOnly? PreferredDate, long? BudgetMin, long? BudgetMax, string Currency,
    DateTimeOffset InvitedAtUtc, DateTimeOffset RespondByUtc, bool Dismissed, bool CanOffer,
    OwnOfferView? Offer, IReadOnlyList<OfferableService> Services);

public static class RequestErrorCodes
{
    public const string TooManyOpen = "request.too_many_open";
    public const string NotOpen = "request.not_open";
    public const string OfferNotAvailable = "offer.not_available";
    public const string AlreadyAccepted = "offer.already_accepted";
    public const string AlreadySent = "offer.already_sent";
    public const string NotReady = "offer.provider_not_ready";
}

public static class RequestEvents
{
    public const string Matched = "request.matched";
    public const string OfferSubmitted = "offer.submitted";
    public const string OfferAccepted = "offer.accepted";
    public const string OffersClosed = "offer.closed";
}

/// <summary>A provider that could be invited to a request.</summary>
public sealed record MatchCandidate(Guid ProviderId, bool IsVerified, double DistanceMeters);

public static class RequestRules
{
    public const int MinDescriptionLength = 10;
    public const int MaxDescriptionLength = 2000;
    public const int MaxOfferTextLength = 1000;
    public const int MaxPreferredDaysAhead = 180;
    public const int MinDurationMinutes = 15;
    public const int MaxDurationMinutes = 24 * 60;
    public const long MaxBudget = 100_000_00;
    /// <summary>An offer must stay valid at least this long, so the consumer has time to read it.</summary>
    public static readonly TimeSpan MinOfferValidity = TimeSpan.FromHours(1);

    public static string Reference(Guid requestId) => $"RQ-{requestId.ToString("N")[^8..].ToUpperInvariant()}";

    /// <summary>Still collecting offers: the consumer may withdraw, providers may offer, an offer may be accepted.</summary>
    public static bool IsOpen(RequestStatus status) => status is RequestStatus.Open or RequestStatus.Matched or RequestStatus.OffersReceived;

    /// <summary>An offer that still counts: waiting for an answer, or accepted.</summary>
    public static bool IsLive(OfferStatus status) => status is OfferStatus.Sent or OfferStatus.Accepted;

    public static void Validate(NewRequest input, DateOnly today, ValidationErrors errors)
    {
        if (input.CategoryId is null) errors.Add("categoryId", "Choose what you need.");
        var description = input.Description?.Trim() ?? "";
        if (description.Length < MinDescriptionLength) errors.Add("description", $"Describe the job in at least {MinDescriptionLength} characters.");
        else if (description.Length > MaxDescriptionLength) errors.Add("description", $"Must be {MaxDescriptionLength} characters or fewer.");
        if (string.IsNullOrWhiteSpace(input.Location)) errors.Add("location", "Enter a ZIP code or city.");
        if (input.PreferredDate is { } date)
        {
            if (date < today) errors.Add("preferredDate", "Choose today or a later day.");
            else if (date > today.AddDays(MaxPreferredDaysAhead)) errors.Add("preferredDate", "Choose a day within the next six months.");
        }
        if (input.BudgetMin is < 0 or > MaxBudget) errors.Add("budgetMin", "Enter an amount of zero or more.");
        if (input.BudgetMax is < 0 or > MaxBudget) errors.Add("budgetMax", "Enter an amount of zero or more.");
        else if (input.BudgetMin is { } min && input.BudgetMax is { } max && max < min) errors.Add("budgetMax", "Must not be below the lower amount.");
    }

    public static void Validate(NewOffer input, DateTimeOffset now, int maxValidDays, ValidationErrors errors)
    {
        if (input.ServiceId is null) errors.Add("serviceId", "Choose which of your services this offer is for.");
        if (input.Amount is null) errors.Add("amount", "Enter your price.");
        if (input.DurationMinutes is < MinDurationMinutes or > MaxDurationMinutes)
            errors.Add("durationMinutes", $"Must be between {MinDurationMinutes} minutes and 24 hours.");
        errors.Required("included", input.Included, MaxOfferTextLength).Optional("exclusions", input.Exclusions, MaxOfferTextLength);
        if (input.ValidUntilUtc is not { } validUntil) errors.Add("validUntilUtc", "Say until when the offer is valid.");
        else if (validUntil < now + MinOfferValidity) errors.Add("validUntilUtc", "The offer must stay valid for at least an hour.");
        else if (validUntil > now.AddDays(maxValidDays)) errors.Add("validUntilUtc", $"An offer can be valid for at most {maxValidDays} days.");
    }

    /// <summary>
    /// Who to invite next: verified providers first, then the nearest, leaving out those
    /// already invited. Deterministic, so the same request always reaches the same providers.
    /// </summary>
    public static IReadOnlyList<Guid> Pick(IEnumerable<MatchCandidate> candidates, IReadOnlySet<Guid> alreadyInvited, int count) =>
        [.. candidates.Where(c => !alreadyInvited.Contains(c.ProviderId))
            .OrderByDescending(c => c.IsVerified).ThenBy(c => c.DistanceMeters).ThenBy(c => c.ProviderId)
            .Select(c => c.ProviderId).Distinct().Take(Math.Max(count, 0))];
}
