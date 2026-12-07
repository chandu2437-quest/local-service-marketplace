using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.Configuration;
using Marketplace.Modules.Bookings.DataAccess;
using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.Modules.Catalog.Managers;
using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Marketplace.Modules.Payments.Managers;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Bookings.Managers;

public interface IBookingManager
{
    /// <summary>
    /// The start times a consumer can choose for a service on the given local days. Public.
    /// With the quote of an accepted offer (readable by the caller), the times fit the job
    /// length agreed in that offer, and a quote-only service can be booked at the agreed price.
    /// </summary>
    Task<ServiceAvailability> GetAvailabilityAsync(Guid serviceId, DateOnly? from, int? days, Guid? quoteId, CancellationToken cancellationToken);
    /// <summary>Reserves a time for a quote for a few minutes. Fails with 409 when someone else has it.</summary>
    Task<HoldInfo> CreateHoldAsync(Guid quoteId, DateTimeOffset startUtc, CancellationToken cancellationToken);
    Task ReleaseHoldAsync(Guid holdId, CancellationToken cancellationToken);
    /// <summary>Turns a hold into a booking awaiting payment. The same idempotency key always returns the same booking.</summary>
    Task<BookingView> CreateAsync(NewBooking input, CancellationToken cancellationToken);
    Task<BookingView> GetAsync(Guid bookingId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingView>> ListMineAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingView>> ListForProviderAsync(Guid providerId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, CancellationToken cancellationToken);
    Task<BookingView> CancelAsync(Guid bookingId, string? reason, CancellationToken cancellationToken);
    Task<BookingView> StartAsync(Guid bookingId, CancellationToken cancellationToken);
    Task<BookingView> CompleteAsync(Guid bookingId, CancellationToken cancellationToken);

    // ---- platform staff ----
    /// <summary>Bookings of every provider, newest first. Admin and support.</summary>
    Task<IReadOnlyList<StaffBookingView>> ListForStaffAsync(StaffBookingQuery query, CancellationToken cancellationToken);
    Task<StaffBookingView> GetForStaffAsync(Guid bookingId, CancellationToken cancellationToken);
    /// <summary>Closes a job the provider left open as done. Admin only; the reason is recorded.</summary>
    Task<StaffBookingView> CompleteAsStaffAsync(Guid bookingId, string? reason, CancellationToken cancellationToken);
}

internal sealed class BookingManager(
    IBookingStore store, Occupancy occupancy, IAddressProtector protector, IQuoteManager quotes, IServiceManager services,
    IPaymentManager payments, IPayoutManager payouts, IEnumerable<IQuoteUseGuard> quoteGuards, IUserDirectory users, ICurrentActor actor, IAuditLog audit, IOutbox outbox,
    IOptions<BookingsOptions> options, IOptions<PaymentsOptions> paymentOptions, TimeProvider clock)
    : IBookingManager
{
    private const string CreateAction = "booking.create";
    private const int MaxSlotDays = 14;
    private const int MaxListSize = 200;
    private BookingsOptions Settings => options.Value;

    // ---- availability ---------------------------------------------------------------------

    public async Task<ServiceAvailability> GetAvailabilityAsync(Guid serviceId, DateOnly? from, int? days, Guid? quoteId, CancellationToken cancellationToken)
    {
        var (service, provider) = await services.GetPublicAsync(serviceId, cancellationToken);
        var agreed = quoteId is { } id ? await AgreedPriceAsync(id, serviceId, cancellationToken) : null;
        var duration = agreed?.DurationMinutes ?? service.DurationMinutes;
        var zone = Zone(provider.TimeZoneId);
        var now = clock.GetUtcNow();
        var first = from ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var count = Math.Clamp(days ?? 7, 1, MaxSlotDays);

        var windows = await WindowsAsync(provider.Id, cancellationToken);
        var reason = service.RequiresQuote && agreed is null ? "This service is priced by quote. Post a request to get a price from the provider."
            : !await payouts.IsReadyAsync(provider.Id, cancellationToken) ? "This provider is not taking online bookings yet."
            : windows.Count == 0 ? "This provider has not set their working hours yet."
            : null;
        if (reason is not null) return new ServiceAvailability(false, reason, provider.TimeZoneId, duration, []);

        var buffer = await occupancy.BufferAsync(provider.Id, cancellationToken);
        var rangeStart = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
        var busy = await store.ListBusyAsync(provider.Id, rangeStart, rangeStart.AddDays(count + 2), now, null, null, cancellationToken);
        var slotDays = ScheduleRules.Slots(first, count, duration, windows, busy, zone, now,
            new SlotRules(Settings.SlotIntervalMinutes, Settings.MinLeadMinutes, Settings.MaxAdvanceDays, buffer));
        return new ServiceAvailability(true, null, provider.TimeZoneId, duration, slotDays);
    }

    /// <summary>The quote of an accepted offer for this service, if the caller may read it; otherwise null.</summary>
    private async Task<QuoteSnapshot?> AgreedPriceAsync(Guid quoteId, Guid serviceId, CancellationToken cancellationToken)
    {
        try
        {
            var quote = await quotes.GetAsync(quoteId, cancellationToken);
            return quote.ServiceId == serviceId && quote.SourceOfferId is not null ? quote : null;
        }
        catch (MarketplaceException e) when (e.Status == 404)
        {
            return null;
        }
    }

    // ---- holds ----------------------------------------------------------------------------

    public async Task<HoldInfo> CreateHoldAsync(Guid quoteId, DateTimeOffset startUtc, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var quote = await quotes.GetAsync(quoteId, cancellationToken);
        var now = clock.GetUtcNow();
        if (quote.IsExpiredAt(now)) throw Errors.Conflict("This price has expired. Get a fresh price to book.", BookingErrorCodes.QuoteExpired);
        var provider = await BookableProviderAsync(quote, cancellationToken);

        var start = startUtc.ToUniversalTime();
        var end = start.AddMinutes(quote.DurationMinutes);
        var windows = await WindowsAsync(provider.Id, cancellationToken);
        if (start < now.AddMinutes(Settings.MinLeadMinutes) || start > now.AddDays(Settings.MaxAdvanceDays)
            || !ScheduleRules.WithinWorkingHours(start, quote.DurationMinutes, windows, Zone(provider.TimeZoneId), Settings.SlotIntervalMinutes))
            throw Unavailable();

        await using var transaction = await store.BeginTransactionAsync(cancellationToken);
        await store.LockProviderAsync(provider.Id, cancellationToken);

        // Choosing another time gives the earlier one back.
        foreach (var earlier in await store.ListActiveHoldsAsync(userId, quoteId, cancellationToken)) earlier.Status = HoldStatus.Released;
        await store.SaveAsync(cancellationToken);

        if (await occupancy.ClashesAsync(provider.Id, start, end, now, null, cancellationToken)) throw Unavailable();

        var hold = new Hold
        {
            Id = Guid.CreateVersion7(), QuoteId = quote.Id, ProviderId = provider.Id, ServiceId = quote.ServiceId, ConsumerUserId = userId,
            StartUtc = start, EndUtc = end, ExpiresAtUtc = now.AddMinutes(Settings.HoldMinutes), Status = HoldStatus.Active, CreatedAtUtc = now,
        };
        store.Add(hold);
        await store.SaveAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToInfo(hold);
    }

    public async Task ReleaseHoldAsync(Guid holdId, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var hold = await store.FindHoldAsync(holdId, cancellationToken);
        if (hold is null || hold.ConsumerUserId != userId) throw Errors.NotFound("Hold not found.");
        if (hold.Status != HoldStatus.Active) return;
        hold.Status = HoldStatus.Released;
        await store.SaveAsync(cancellationToken);
    }

    // ---- bookings -------------------------------------------------------------------------

    public async Task<BookingView> CreateAsync(NewBooking input, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var key = input.IdempotencyKey?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > BookingRules.MaxIdempotencyKeyLength)
            throw Errors.Invalid("idempotencyKey", "Send an Idempotency-Key header (up to 100 characters) so a retry cannot book twice.");
        if (await store.FindIdempotentResultAsync(userId, CreateAction, key, cancellationToken) is { } existing)
            return await GetAsync(existing, cancellationToken);

        var hold = await store.FindHoldAsync(input.HoldId, cancellationToken);
        if (hold is null || hold.ConsumerUserId != userId) throw Errors.NotFound("Hold not found.");
        var quote = await quotes.GetAsync(hold.QuoteId, cancellationToken);

        var errors = new ValidationErrors().Optional("accessInstructions", input.AccessInstructions, BookingRules.MaxInstructionsLength);
        BookingRules.ValidateAddress(input.Address, errors);
        // The price was worked out for one area; a job somewhere else needs its own price.
        if (!errors.Any && !string.Equals(input.Address!.PostalCode!.Trim(), quote.PostalCode, StringComparison.OrdinalIgnoreCase))
            errors.Add("address.postalCode", $"This price is for {quote.PostalCode}. Get a new price for a job in another area.");
        errors.ThrowIfAny();
        var provider = await BookableProviderAsync(quote, cancellationToken);

        await using var transaction = await store.BeginTransactionAsync(cancellationToken);
        await store.LockProviderAsync(provider.Id, cancellationToken);
        // A retry that raced the first attempt waited on the lock; the first one's result is there now.
        if (await store.FindIdempotentResultAsync(userId, CreateAction, key, cancellationToken) is { } raced)
        {
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            return await GetAsync(raced, cancellationToken);
        }

        var now = clock.GetUtcNow();
        if (hold.Status != HoldStatus.Active || hold.ExpiresAtUtc <= now)
            throw Errors.Conflict("The time you chose is no longer reserved. Choose a time again.", BookingErrorCodes.HoldExpired);

        var address = input.Address!;
        var booking = new Booking
        {
            Id = Guid.CreateVersion7(), QuoteId = quote.Id, HoldId = hold.Id, ServiceId = quote.ServiceId, ProviderId = provider.Id,
            ConsumerUserId = userId, ServiceName = quote.ServiceName, ProviderName = quote.ProviderName, TimeZoneId = provider.TimeZoneId,
            DurationMinutes = quote.DurationMinutes, Total = quote.Total, Currency = quote.Currency,
            CommissionBasisPoints = paymentOptions.Value.CommissionBasisPoints,
            StartUtc = hold.StartUtc, EndUtc = hold.EndUtc, Status = BookingStatus.PaymentPending, PaymentDueAtUtc = hold.ExpiresAtUtc,
            PrivateDetails = protector.Protect(new PrivateBookingDetails(
                new ServiceAddress(address.Line1!.Trim(), Clean(address.Line2), address.City!.Trim(), address.Region!.Trim(), address.PostalCode!.Trim()),
                Clean(input.AccessInstructions))),
            PostalCode = quote.PostalCode, CreatedAtUtc = now, UpdatedAtUtc = now,
        };
        hold.Status = HoldStatus.Converted;
        store.Add(booking);
        store.Add(new IdempotencyRecord { UserId = userId, Action = CreateAction, Key = key, ResourceId = booking.Id, CreatedAtUtc = now });
        audit.Record("booking.created", "Booking", booking.Id.ToString(), data: new { booking.ProviderId, booking.ServiceId, booking.Total });
        // Saves the booking and its payment together; the processor is asked with the booking's own key.
        await payments.CreateForBookingAsync(new NewPayment(
            booking.Id, userId, provider.Id, booking.Total, booking.Currency, $"{booking.ServiceName} with {booking.ProviderName}", $"booking:{booking.Id:N}"), cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return await GetAsync(booking.Id, cancellationToken);
    }

    public async Task<BookingView> GetAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await store.FindAsync(bookingId, cancellationToken);
        if (booking is null || RoleIn(booking) is not { } role) throw Errors.NotFound("Booking not found.");
        await ExpireIfDueAsync(booking, cancellationToken);
        var payment = await payments.FindForBookingAsync(booking.Id, cancellationToken);
        return ToView(booking, role, payment);
    }

    public async Task<IReadOnlyList<BookingView>> ListMineAsync(CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        return await ToViewsAsync(await store.ListForConsumerAsync(userId, MaxListSize, cancellationToken), _ => BookingActor.Consumer, cancellationToken);
    }

    public async Task<IReadOnlyList<BookingView>> ListForProviderAsync(Guid providerId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, CancellationToken cancellationToken)
    {
        RequireUser();
        var isMember = actor.HasProviderRole(providerId, ProviderRole.Staff);
        if (!isMember && !actor.CanReadAllTenants) throw Errors.Forbidden();
        var from = fromUtc ?? clock.GetUtcNow().AddDays(-1);
        var to = toUtc ?? from.AddDays(60);
        if (to <= from) throw Errors.Invalid("to", "Must be after 'from'.");
        var bookings = await store.ListForProviderAsync(providerId, from, to, MaxListSize, cancellationToken);
        return await ToViewsAsync(bookings, _ => isMember ? BookingActor.Provider : BookingActor.Staff, cancellationToken);
    }

    public async Task<BookingView> CancelAsync(Guid bookingId, string? reason, CancellationToken cancellationToken)
    {
        var (booking, role) = await ForActionAsync(bookingId, cancellationToken);
        if (role != BookingActor.Consumer) new ValidationErrors().Required("reason", reason, BookingRules.MaxReasonLength).ThrowIfAny();
        else new ValidationErrors().Optional("reason", reason, BookingRules.MaxReasonLength).ThrowIfAny();
        if (role == BookingActor.Staff && !actor.CanWriteAllTenants) throw Errors.Forbidden();
        Move(booking, BookingAction.Cancel, role);

        var now = clock.GetUtcNow();
        booking.CancellationReason = Clean(reason);
        booking.CancelledByUserId = actor.UserId;
        var refund = BookingRules.RefundsOnCancel(role, booking.StartUtc, now, Settings.FreeCancellationHours);
        audit.Record("booking.cancelled", "Booking", booking.Id.ToString(), booking.CancellationReason, new { by = role.ToString(), refund });
        outbox.Enqueue(BookingEvents.Cancelled, BookingEvents.Describe(booking, by: role.ToString()));
        // Saves the cancellation, with the refund when one is due.
        if (refund) await payments.RefundInFullAsync(booking.Id, cancellationToken);
        else await store.SaveAsync(cancellationToken);
        return await GetAsync(bookingId, cancellationToken);
    }

    public Task<BookingView> StartAsync(Guid bookingId, CancellationToken cancellationToken) =>
        ProviderActionAsync(bookingId, BookingAction.Start, "booking.started", cancellationToken);

    public Task<BookingView> CompleteAsync(Guid bookingId, CancellationToken cancellationToken) =>
        ProviderActionAsync(bookingId, BookingAction.Complete, "booking.completed", cancellationToken);

    // ---- platform staff -------------------------------------------------------------------

    public async Task<IReadOnlyList<StaffBookingView>> ListForStaffAsync(StaffBookingQuery query, CancellationToken cancellationToken)
    {
        RequireStaff();
        if (query.Status is { } status && !Enum.IsDefined(status)) throw Errors.Invalid("status", "Unknown status.");
        if (query.Attention is { } attention && !Enum.IsDefined(attention)) throw Errors.Invalid("attention", "Unknown value.");
        if (query.Search is { Length: > 100 }) throw Errors.Invalid("search", "Must be 100 characters or fewer.");
        var bookings = await store.ListForStaffAsync(query, clock.GetUtcNow(), Math.Clamp(query.Limit ?? 50, 1, MaxListSize), cancellationToken);
        return await ToStaffViewsAsync(bookings, cancellationToken);
    }

    public async Task<StaffBookingView> GetForStaffAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        RequireStaff();
        var booking = (await store.GetManyAsync([bookingId], cancellationToken)).FirstOrDefault() ?? throw Errors.NotFound("Booking not found.");
        return (await ToStaffViewsAsync([booking], cancellationToken))[0];
    }

    public async Task<StaffBookingView> CompleteAsStaffAsync(Guid bookingId, string? reason, CancellationToken cancellationToken)
    {
        RequireStaff();
        if (!actor.CanWriteAllTenants) throw Errors.Forbidden();
        new ValidationErrors().Required("reason", reason, BookingRules.MaxReasonLength).ThrowIfAny();
        var booking = await store.FindAsync(bookingId, cancellationToken) ?? throw Errors.NotFound("Booking not found.");
        // Staff never settle a booking they are a party to.
        if (RoleIn(booking) != BookingActor.Staff) throw Errors.Forbidden("You are a party to this booking, so another member of staff has to settle it.");
        await ExpireIfDueAsync(booking, cancellationToken);
        Move(booking, BookingAction.Complete, BookingActor.Staff);
        audit.Record("booking.completed", "Booking", booking.Id.ToString(), reason!.Trim(), new { by = nameof(BookingActor.Staff) });
        outbox.Enqueue(BookingEvents.Completed, BookingEvents.Describe(booking, by: nameof(BookingActor.Staff)));
        await store.SaveAsync(cancellationToken);
        return await GetForStaffAsync(bookingId, cancellationToken);
    }

    private void RequireStaff()
    {
        RequireUser();
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
    }

    private async Task<IReadOnlyList<StaffBookingView>> ToStaffViewsAsync(IReadOnlyList<Booking> bookings, CancellationToken cancellationToken)
    {
        var views = await ToViewsAsync(bookings, _ => BookingActor.Staff, cancellationToken);
        var people = await users.GetAsync([.. bookings.Select(b => b.ConsumerUserId).Distinct()], cancellationToken);
        var now = clock.GetUtcNow();
        return [.. bookings.Zip(views, (booking, view) =>
        {
            var person = people.GetValueOrDefault(booking.ConsumerUserId);
            return new StaffBookingView(view, BookingRules.Attention(view.Status, booking.EndUtc, booking.UpdatedAtUtc, now),
                person?.DisplayName ?? "", person?.Email ?? "");
        })];
    }

    // ---- helpers --------------------------------------------------------------------------

    private async Task<BookingView> ProviderActionAsync(Guid bookingId, BookingAction action, string auditAction, CancellationToken cancellationToken)
    {
        var (booking, role) = await ForActionAsync(bookingId, cancellationToken);
        Move(booking, action, role);
        audit.Record(auditAction, "Booking", booking.Id.ToString());
        if (action == BookingAction.Complete) outbox.Enqueue(BookingEvents.Completed, BookingEvents.Describe(booking, by: role.ToString()));
        await store.SaveAsync(cancellationToken);
        return await GetAsync(bookingId, cancellationToken);
    }

    private async Task<(Booking Booking, BookingActor Role)> ForActionAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        RequireUser();
        var booking = await store.FindAsync(bookingId, cancellationToken);
        if (booking is null || RoleIn(booking) is not { } role) throw Errors.NotFound("Booking not found.");
        await ExpireIfDueAsync(booking, cancellationToken);
        return (booking, role);
    }

    private void Move(Booking booking, BookingAction action, BookingActor by)
    {
        booking.Status = BookingRules.Next(booking.Status, action, by)
            ?? throw Errors.Conflict($"A booking that is {Words(booking.Status)} cannot be changed this way.", BookingErrorCodes.InvalidTransition);
        booking.UpdatedAtUtc = clock.GetUtcNow();
    }

    /// <summary>An unpaid booking past its deadline has already lost its time; record that when it is next looked at.</summary>
    private async Task ExpireIfDueAsync(Booking booking, CancellationToken cancellationToken)
    {
        if (booking.Status != BookingStatus.PaymentPending || booking.PaymentDueAtUtc > clock.GetUtcNow()) return;
        booking.Status = BookingStatus.Expired;
        booking.UpdatedAtUtc = clock.GetUtcNow();
        await store.SaveAsync(cancellationToken);
    }

    /// <summary>How the caller relates to a booking; null when they may not see it.</summary>
    private BookingActor? RoleIn(Booking booking) =>
        booking.ConsumerUserId == actor.UserId ? BookingActor.Consumer
        : actor.HasProviderRole(booking.ProviderId, ProviderRole.Staff) ? BookingActor.Provider
        : actor.CanReadAllTenants ? BookingActor.Staff
        : null;

    private async Task<ProviderRef> BookableProviderAsync(QuoteSnapshot quote, CancellationToken cancellationToken)
    {
        MarketplaceException NotBookable(string message) => Errors.Conflict(message, BookingErrorCodes.NotBookable);
        ProviderRef provider;
        try
        {
            (_, provider) = await services.GetPublicAsync(quote.ServiceId, cancellationToken);
        }
        catch (MarketplaceException e) when (e.Status == 404)
        {
            throw NotBookable("This service is no longer offered.");
        }
        if (!await payouts.IsReadyAsync(provider.Id, cancellationToken)) throw NotBookable("This provider is not taking online bookings yet.");
        // A price agreed in an offer stands only while that offer is still the accepted one.
        if (quote.SourceOfferId is { } offerId)
            foreach (var guard in quoteGuards)
                if (await guard.WhyUnusableAsync(quote.Id, offerId, cancellationToken) is { } reason) throw NotBookable(reason);
        return provider;
    }

    private async Task<IReadOnlyList<WorkingWindow>> WindowsAsync(Guid providerId, CancellationToken cancellationToken) =>
        [.. (await store.ListWindowsAsync(providerId, tracked: false, cancellationToken)).Select(w => new WorkingWindow(w.Day, w.StartMinute, w.EndMinute))];

    private async Task<IReadOnlyList<BookingView>> ToViewsAsync(IReadOnlyList<Booking> bookings, Func<Booking, BookingActor> role, CancellationToken cancellationToken)
    {
        var paid = await payments.GetForBookingsAsync([.. bookings.Select(b => b.Id)], cancellationToken);
        return [.. bookings.Select(b => ToView(b, role(b), paid.GetValueOrDefault(b.Id)))];
    }

    private BookingView ToView(Booking b, BookingActor role, PaymentInfo? payment)
    {
        var now = clock.GetUtcNow();
        // Unpaid and past the deadline reads as expired even before it is recorded.
        var status = b.Status == BookingStatus.PaymentPending && b.PaymentDueAtUtc <= now ? BookingStatus.Expired : b.Status;
        // The provider learns the address only once the booking is theirs to carry out.
        var mayReadAddress = role != BookingActor.Provider || status is BookingStatus.Confirmed or BookingStatus.InProgress or BookingStatus.Completed;
        var details = mayReadAddress ? protector.Unprotect(b.PrivateDetails) : null;
        var canCancel = BookingRules.Next(status, BookingAction.Cancel, role) is not null && (role != BookingActor.Staff || actor.CanWriteAllTenants);
        return new BookingView(b.Id, BookingRules.Reference(b.Id), status, b.QuoteId, b.ServiceId, b.ProviderId, b.ConsumerUserId,
            b.ServiceName, b.ProviderName, b.TimeZoneId, b.StartUtc, b.EndUtc, b.DurationMinutes, b.Total, b.Currency, b.CreatedAtUtc,
            status == BookingStatus.PaymentPending ? b.PaymentDueAtUtc : null,
            details?.Address, details?.AccessInstructions, b.CancellationReason, canCancel,
            canCancel && BookingRules.RefundsOnCancel(role, b.StartUtc, now, Settings.FreeCancellationHours),
            payment?.Status, payment?.RefundedAmount ?? 0, Convert.ToBase64String(b.RowVersion));
    }

    private Guid RequireUser() => actor.UserId ?? throw Errors.Unauthenticated();

    private static HoldInfo ToInfo(Hold h) => new(h.Id, h.QuoteId, h.ProviderId, h.StartUtc, h.EndUtc, h.ExpiresAtUtc, h.Status);

    private static MarketplaceException Unavailable() =>
        Errors.Conflict("That time is no longer available. Choose another time.", BookingErrorCodes.SlotUnavailable);

    private static TimeZoneInfo Zone(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string Words(BookingStatus status) => status switch
    {
        BookingStatus.PaymentPending => "waiting for payment",
        BookingStatus.InProgress => "in progress",
        _ => status.ToString().ToLowerInvariant(),
    };
}
