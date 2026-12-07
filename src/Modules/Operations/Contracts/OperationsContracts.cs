using Marketplace.Modules.Operations.BusinessObjects;

namespace Marketplace.Modules.Operations.Contracts;

public sealed record OpenCaseRequest(Guid BookingId, CaseKind Kind, string? Description);

public sealed record CaseMessageRequest(string? Body);

/// <param name="Internal">True for a note among staff; false for a reply the opener reads.</param>
public sealed record StaffCaseMessageRequest(string? Body, bool Internal);

public sealed record ResolveCaseRequest(CaseOutcome Outcome, string? Resolution);

/// <param name="AuthorName">Staff read as "Support" to the person who opened the case.</param>
public sealed record CaseMessageResponse(Guid Id, CaseParty From, string AuthorName, string Body, bool Internal, DateTimeOffset CreatedAtUtc);

/// <param name="OpenedByEmail">Only for platform staff.</param>
/// <param name="Overdue">Staff have not answered within the response time.</param>
/// <param name="Messages">Empty in lists; filled when one case is read.</param>
public sealed record CaseResponse(
    Guid Id, string Reference, CaseKind Kind, CaseStatus Status, CaseParty OpenedAs, Guid BookingId, string BookingReference,
    string ServiceName, string ProviderName, Guid ProviderId, string Description,
    Guid OpenedByUserId, string OpenedByName, string? OpenedByEmail, Guid? OwnerUserId, string? OwnerName,
    DateTimeOffset CreatedAtUtc, DateTimeOffset DueAtUtc, DateTimeOffset? FirstRespondedAtUtc, bool Overdue,
    CaseOutcome? Outcome, string? Resolution, DateTimeOffset? ResolvedAtUtc, IReadOnlyList<CaseMessageResponse> Messages);

/// <param name="ActorKind">user, admin, support or system.</param>
/// <param name="DataJson">Extra facts as JSON; never personal data.</param>
public sealed record AuditEntryResponse(
    long Id, DateTimeOffset OccurredAtUtc, Guid? ActorUserId, string? ActorName, string ActorKind, string Action,
    string EntityType, string EntityId, string? Reason, string? DataJson);

/// <param name="LastError">The kind of the last failure, never its message.</param>
public sealed record DeadLetterResponse(Guid Id, string Type, DateTimeOffset OccurredAtUtc, DateTimeOffset SetAsideAtUtc, int Attempts, string? LastError);

public sealed record FeatureFlagResponse(string Name, bool Enabled);
