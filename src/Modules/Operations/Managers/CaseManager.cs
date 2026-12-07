using Marketplace.Modules.Operations.BusinessObjects;
using Marketplace.Modules.Operations.Configuration;
using Marketplace.Modules.Operations.DataAccess;
using Marketplace.Modules.Operations.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Operations.Managers;

/// <summary>
/// Support cases (ADR 0012). The consumer or the provider of a booking reports a problem;
/// platform staff take the case, write to its opener, keep notes among themselves and
/// resolve it with a recorded outcome. Only the opener and staff ever see a case.
/// </summary>
public interface ICaseManager
{
    Task<CaseView> OpenAsync(NewCase input, CancellationToken cancellationToken);
    Task<IReadOnlyList<CaseView>> ListMineAsync(CancellationToken cancellationToken);
    /// <summary>A case as the person who opened it sees it. 404 for anyone else.</summary>
    Task<CaseView> GetMineAsync(Guid caseId, CancellationToken cancellationToken);
    Task<CaseView> AddMessageAsync(Guid caseId, string? body, CancellationToken cancellationToken);

    // ---- platform staff (admin and support) ----
    Task<IReadOnlyList<CaseView>> ListForStaffAsync(StaffCaseQuery query, CancellationToken cancellationToken);
    Task<CaseView> GetForStaffAsync(Guid caseId, CancellationToken cancellationToken);
    /// <summary>Makes the caller the member of staff working on the case.</summary>
    Task<CaseView> TakeAsync(Guid caseId, CancellationToken cancellationToken);
    /// <summary>A reply to the opener, or (internal) a note among staff.</summary>
    Task<CaseView> AddStaffMessageAsync(Guid caseId, string? body, bool isInternal, CancellationToken cancellationToken);
    Task<CaseView> ResolveAsync(Guid caseId, CaseOutcome outcome, string? resolution, CancellationToken cancellationToken);
}

internal sealed class CaseManager(
    ICaseStore store, IBookingDirectory bookings, IUserDirectory users, ICurrentActor actor, IAuditLog audit, IOutbox outbox,
    IOptions<OperationsOptions> options, TimeProvider clock) : ICaseManager
{
    private const int MaxListSize = 200;
    private bool IsStaff => actor.PlatformRole is PlatformRole.Admin or PlatformRole.Support;

    // ---- the person who reports -----------------------------------------------------------

    public async Task<CaseView> OpenAsync(NewCase input, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var errors = new ValidationErrors().Required("description", input.Description, CaseRules.MaxDescriptionLength);
        if (!Enum.IsDefined(input.Kind)) errors.Add("kind", "Choose what the problem is about.");
        errors.ThrowIfAny();

        var booking = await bookings.FindAsync(input.BookingId, cancellationToken);
        CaseParty? party = booking is null ? null
            : booking.ConsumerUserId == userId ? CaseParty.Consumer
            : actor.HasProviderRole(booking.ProviderId, ProviderRole.Staff) ? CaseParty.Provider
            : IsStaff ? CaseParty.Staff
            : null;
        if (booking is null || party is null) throw Errors.NotFound("Booking not found.");

        var now = clock.GetUtcNow();
        var opened = new SupportCase
        {
            Id = Guid.CreateVersion7(), BookingId = booking.Id, ProviderId = booking.ProviderId, Kind = input.Kind, Status = CaseStatus.Open,
            Description = input.Description!.Trim(), OpenedByUserId = userId, OpenedAs = party.Value,
            DueAtUtc = now.AddHours(options.Value.CaseResponseHours), CreatedAtUtc = now, UpdatedAtUtc = now,
        };
        store.Add(opened);
        audit.Record("case.opened", "Case", opened.Id.ToString(), data: new { bookingId = booking.Id, kind = opened.Kind.ToString(), by = party.ToString() });
        outbox.Enqueue(CaseEvents.Opened, Describe(opened, booking, new { responseHours = options.Value.CaseResponseHours }));
        if (!await store.TrySaveAsync(cancellationToken))
            throw Errors.Conflict("You already have an open case about this booking. Add your message to it instead.", CaseErrorCodes.AlreadyOpen);
        return await ToViewAsync(opened, forStaff: false, cancellationToken);
    }

    public async Task<IReadOnlyList<CaseView>> ListMineAsync(CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        return await ToViewsAsync(await store.ListOpenedByAsync(userId, MaxListSize, cancellationToken), forStaff: false, withMessages: false, cancellationToken);
    }

    public async Task<CaseView> GetMineAsync(Guid caseId, CancellationToken cancellationToken) =>
        await ToViewAsync(await FindOwnAsync(caseId, cancellationToken), forStaff: false, cancellationToken);

    public async Task<CaseView> AddMessageAsync(Guid caseId, string? body, CancellationToken cancellationToken)
    {
        var own = await FindOwnAsync(caseId, cancellationToken);
        RequireOpen(own);
        new ValidationErrors().Required("body", body, CaseRules.MaxMessageLength).ThrowIfAny();
        var now = clock.GetUtcNow();
        store.Add(new CaseMessage
        {
            Id = Guid.CreateVersion7(), CaseId = own.Id, AuthorUserId = own.OpenedByUserId, From = own.OpenedAs, Body = body!.Trim(), CreatedAtUtc = now,
        });
        own.UpdatedAtUtc = now;
        await SaveAsync(cancellationToken);
        return await ToViewAsync(own, forStaff: false, cancellationToken);
    }

    // ---- platform staff -------------------------------------------------------------------

    public async Task<IReadOnlyList<CaseView>> ListForStaffAsync(StaffCaseQuery query, CancellationToken cancellationToken)
    {
        var staffId = RequireStaff();
        if (query.Status is { } status && !Enum.IsDefined(status)) throw Errors.Invalid("status", "Unknown status.");
        var cases = await store.ListForStaffAsync(query, staffId, clock.GetUtcNow(), Math.Clamp(query.Limit ?? 50, 1, MaxListSize), cancellationToken);
        return await ToViewsAsync(cases, forStaff: true, withMessages: false, cancellationToken);
    }

    public async Task<CaseView> GetForStaffAsync(Guid caseId, CancellationToken cancellationToken)
    {
        RequireStaff();
        var found = await store.FindAsync(caseId, cancellationToken) ?? throw Errors.NotFound("Case not found.");
        return await ToViewAsync(found, forStaff: true, cancellationToken);
    }

    public async Task<CaseView> TakeAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var (found, staffId) = await ForStaffWorkAsync(caseId, cancellationToken);
        if (found.OwnerUserId != staffId)
        {
            audit.Record("case.taken", "Case", found.Id.ToString(), data: new { previousOwner = found.OwnerUserId });
            (found.OwnerUserId, found.Status, found.UpdatedAtUtc) = (staffId, CaseStatus.InProgress, clock.GetUtcNow());
            await SaveAsync(cancellationToken);
        }
        return await ToViewAsync(found, forStaff: true, cancellationToken);
    }

    public async Task<CaseView> AddStaffMessageAsync(Guid caseId, string? body, bool isInternal, CancellationToken cancellationToken)
    {
        var (found, staffId) = await ForStaffWorkAsync(caseId, cancellationToken);
        new ValidationErrors().Required("body", body, CaseRules.MaxMessageLength).ThrowIfAny();
        var now = clock.GetUtcNow();
        store.Add(new CaseMessage
        {
            Id = Guid.CreateVersion7(), CaseId = found.Id, AuthorUserId = staffId, From = CaseParty.Staff, Body = body!.Trim(), Internal = isInternal, CreatedAtUtc = now,
        });
        found.UpdatedAtUtc = now;
        // What was written stays in the case; the audit log records only that it was.
        audit.Record(isInternal ? "case.note_added" : "case.replied", "Case", found.Id.ToString());
        if (!isInternal)
        {
            found.FirstRespondedAtUtc ??= now;
            outbox.Enqueue(CaseEvents.Replied, Describe(found, await bookings.FindAsync(found.BookingId, cancellationToken)));
        }
        await SaveAsync(cancellationToken);
        return await ToViewAsync(found, forStaff: true, cancellationToken);
    }

    public async Task<CaseView> ResolveAsync(Guid caseId, CaseOutcome outcome, string? resolution, CancellationToken cancellationToken)
    {
        var (found, staffId) = await ForStaffWorkAsync(caseId, cancellationToken);
        var errors = new ValidationErrors().Required("resolution", resolution, CaseRules.MaxResolutionLength);
        if (!Enum.IsDefined(outcome)) errors.Add("outcome", "Choose how the case ended.");
        errors.ThrowIfAny();

        var now = clock.GetUtcNow();
        (found.Status, found.Outcome, found.Resolution, found.ResolvedByUserId, found.ResolvedAtUtc, found.UpdatedAtUtc) =
            (CaseStatus.Resolved, outcome, resolution!.Trim(), staffId, now, now);
        found.OwnerUserId ??= staffId;
        found.FirstRespondedAtUtc ??= now;
        audit.Record("case.resolved", "Case", found.Id.ToString(), data: new { outcome = outcome.ToString(), bookingId = found.BookingId });
        outbox.Enqueue(CaseEvents.Resolved, Describe(found, await bookings.FindAsync(found.BookingId, cancellationToken)));
        await SaveAsync(cancellationToken);
        return await ToViewAsync(found, forStaff: true, cancellationToken);
    }

    // ---- helpers --------------------------------------------------------------------------

    private async Task<SupportCase> FindOwnAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var found = await store.FindAsync(caseId, cancellationToken);
        return found is not null && found.OpenedByUserId == userId ? found : throw Errors.NotFound("Case not found.");
    }

    private async Task<(SupportCase Case, Guid StaffId)> ForStaffWorkAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var staffId = RequireStaff();
        var found = await store.FindAsync(caseId, cancellationToken) ?? throw Errors.NotFound("Case not found.");
        // Staff never handle a complaint they made themselves as a customer or a provider.
        if (found.OpenedByUserId == staffId && found.OpenedAs != CaseParty.Staff)
            throw Errors.Conflict("You opened this case yourself, so another member of staff has to handle it.", CaseErrorCodes.OwnCase);
        RequireOpen(found);
        return (found, staffId);
    }

    private static void RequireOpen(SupportCase found)
    {
        if (!CaseRules.IsOpen(found.Status))
            throw Errors.Conflict("This case is resolved. Open a new one if the problem is not solved.", CaseErrorCodes.Closed);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (!await store.TrySaveAsync(cancellationToken)) throw Errors.Stale();
    }

    /// <summary>What notifications need to say; never what anyone wrote in the case.</summary>
    private static object Describe(SupportCase c, BookingRef? booking, object? extra = null) => new
    {
        caseId = c.Id, reference = CaseRules.Reference(c.Id), bookingId = c.BookingId, bookingReference = booking?.Reference,
        // Staff who open a case themselves need no email about it.
        openedByUserId = c.OpenedAs == CaseParty.Staff ? (Guid?)null : c.OpenedByUserId,
        kind = c.Kind.ToString(), outcome = c.Outcome?.ToString(), extra,
    };

    private async Task<CaseView> ToViewAsync(SupportCase found, bool forStaff, CancellationToken cancellationToken) =>
        (await ToViewsAsync([found], forStaff, withMessages: true, cancellationToken))[0];

    private async Task<IReadOnlyList<CaseView>> ToViewsAsync(IReadOnlyList<SupportCase> cases, bool forStaff, bool withMessages, CancellationToken cancellationToken)
    {
        var messages = new Dictionary<Guid, IReadOnlyList<CaseMessage>>();
        if (withMessages)
            foreach (var c in cases)
                messages[c.Id] = [.. (await store.ListMessagesAsync(c.Id, cancellationToken)).Where(m => forStaff || !m.Internal)];

        var booked = await bookings.GetAsync([.. cases.Select(c => c.BookingId).Distinct()], cancellationToken);
        var people = await users.GetAsync([.. cases.SelectMany(c => new[] { c.OpenedByUserId, c.OwnerUserId ?? c.OpenedByUserId })
            .Concat(messages.Values.SelectMany(list => list.Select(m => m.AuthorUserId))).Distinct()], cancellationToken);
        string Name(Guid id) => people.GetValueOrDefault(id)?.DisplayName ?? "";
        var now = clock.GetUtcNow();

        return [.. cases.Select(c =>
        {
            var booking = booked.GetValueOrDefault(c.BookingId);
            return new CaseView(c.Id, CaseRules.Reference(c.Id), c.Kind, c.Status, c.OpenedAs, c.BookingId, booking?.Reference ?? "",
                booking?.ServiceName ?? "", booking?.ProviderName ?? "", c.ProviderId, c.Description,
                c.OpenedByUserId, Name(c.OpenedByUserId), forStaff ? people.GetValueOrDefault(c.OpenedByUserId)?.Email : null,
                c.OwnerUserId, c.OwnerUserId is { } owner ? (forStaff ? Name(owner) : CaseRules.StaffName) : null,
                c.CreatedAtUtc, c.DueAtUtc, c.FirstRespondedAtUtc, CaseRules.Overdue(c.Status, c.DueAtUtc, c.FirstRespondedAtUtc, now),
                c.Outcome, c.Resolution, c.ResolvedAtUtc,
                [.. messages.GetValueOrDefault(c.Id, []).Select(m => new CaseMessageView(m.Id, m.From,
                    m.From == CaseParty.Staff && !forStaff ? CaseRules.StaffName : Name(m.AuthorUserId), m.Body, m.Internal, m.CreatedAtUtc))]);
        })];
    }

    private Guid RequireUser() => actor.UserId ?? throw Errors.Unauthenticated();

    private Guid RequireStaff()
    {
        var userId = RequireUser();
        return IsStaff ? userId : throw Errors.Forbidden();
    }
}
