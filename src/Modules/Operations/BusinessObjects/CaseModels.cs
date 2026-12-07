namespace Marketplace.Modules.Operations.BusinessObjects;

/// <summary>What a support case is about. The kinds of the support playbook.</summary>
public enum CaseKind
{
    /// <summary>Someone did not turn up.</summary>
    NoShow = 0,
    /// <summary>The work was not what was agreed.</summary>
    Quality = 1,
    /// <summary>A charge or refund looks wrong.</summary>
    Payment = 2,
    Safety = 3,
    Other = 4,
}

public enum CaseStatus
{
    Open = 0,
    /// <summary>A member of staff has taken it.</summary>
    InProgress = 1,
    Resolved = 2,
}

/// <summary>How a case ended. What was done about it is in the resolution text and the audit log.</summary>
public enum CaseOutcome
{
    NoAction = 0,
    Refunded = 1,
    ProviderWarned = 2,
    ListingSuspended = 3,
    Other = 4,
}

/// <summary>In which capacity someone takes part in a case.</summary>
public enum CaseParty { Consumer = 0, Provider = 1, Staff = 2 }

public sealed record NewCase(Guid BookingId, CaseKind Kind, string? Description);

/// <param name="AuthorName">A staff author reads as "Support" to the person who opened the case.</param>
/// <param name="Internal">A note among staff; never shown to the person who opened the case.</param>
public sealed record CaseMessageView(Guid Id, CaseParty From, string AuthorName, string Body, bool Internal, DateTimeOffset CreatedAtUtc);

/// <summary>A support case as its opener or platform staff see it.</summary>
/// <param name="OpenedByEmail">For staff only, so the person can be contacted.</param>
/// <param name="Overdue">Not answered by staff within the response time.</param>
public sealed record CaseView(
    Guid Id, string Reference, CaseKind Kind, CaseStatus Status, CaseParty OpenedAs, Guid BookingId, string BookingReference,
    string ServiceName, string ProviderName, Guid ProviderId, string Description,
    Guid OpenedByUserId, string OpenedByName, string? OpenedByEmail, Guid? OwnerUserId, string? OwnerName,
    DateTimeOffset CreatedAtUtc, DateTimeOffset DueAtUtc, DateTimeOffset? FirstRespondedAtUtc, bool Overdue,
    CaseOutcome? Outcome, string? Resolution, DateTimeOffset? ResolvedAtUtc, IReadOnlyList<CaseMessageView> Messages);

public sealed record StaffCaseQuery(CaseStatus? Status, bool OpenOnly, bool MineOnly, bool OverdueOnly, Guid? BookingId, int? Limit);

public static class CaseErrorCodes
{
    public const string AlreadyOpen = "case.already_open";
    public const string Closed = "case.closed";
    public const string OwnCase = "case.own_case";
}

public static class CaseEvents
{
    public const string Opened = "case.opened";
    public const string Replied = "case.replied";
    public const string Resolved = "case.resolved";
}

public static class CaseRules
{
    public const int MaxDescriptionLength = 2000;
    public const int MaxMessageLength = 2000;
    public const int MaxResolutionLength = 2000;
    public const string StaffName = "Support";

    /// <summary>A reference people can read out, derived from the case id.</summary>
    public static string Reference(Guid caseId) => $"CS-{caseId.ToString("N")[^8..].ToUpperInvariant()}";

    /// <summary>Whether staff have let the response time pass without answering.</summary>
    public static bool Overdue(CaseStatus status, DateTimeOffset dueAtUtc, DateTimeOffset? firstRespondedAtUtc, DateTimeOffset now) =>
        status != CaseStatus.Resolved && firstRespondedAtUtc is null && dueAtUtc <= now;

    /// <summary>Whether staff may still work on a case, and its opener still write to it.</summary>
    public static bool IsOpen(CaseStatus status) => status != CaseStatus.Resolved;
}
