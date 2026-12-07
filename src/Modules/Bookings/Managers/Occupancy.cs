using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.Configuration;
using Marketplace.Modules.Bookings.DataAccess;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Bookings.Managers;

/// <summary>Answers whether a stretch of a provider's time is already taken. Call it while holding the provider lock.</summary>
internal sealed class Occupancy(IBookingStore store, IOptions<BookingsOptions> options)
{
    public async Task<int> BufferAsync(Guid providerId, CancellationToken cancellationToken) =>
        (await store.FindScheduleAsync(providerId, cancellationToken))?.TravelBufferMinutes ?? options.Value.DefaultTravelBufferMinutes;

    public async Task<bool> ClashesAsync(Guid providerId, DateTimeOffset start, DateTimeOffset end, DateTimeOffset now,
        Guid? ignoreBookingId, CancellationToken cancellationToken)
    {
        var buffer = await BufferAsync(providerId, cancellationToken);
        var margin = TimeSpan.FromMinutes(buffer);
        var busy = await store.ListBusyAsync(providerId, start - margin, end + margin, now, null, ignoreBookingId, cancellationToken);
        return busy.Any(b => ScheduleRules.Clashes(start, end, b, buffer));
    }
}

/// <summary>
/// What a payment outcome does to its booking. Called by Payments inside the payment's
/// transaction; kept apart from the booking manager so the two modules do not depend on
/// each other in a circle.
/// </summary>
internal sealed class BookingPaymentOutcomes(IBookingStore store, Occupancy occupancy, IOutbox outbox, TimeProvider clock) : IPaymentOutcomeHandler
{
    public async Task<PaymentAcceptance> PaymentSucceededAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await store.FindAsync(bookingId, cancellationToken);
        if (booking is null) return PaymentAcceptance.RefundRequired;
        await store.LockProviderAsync(booking.ProviderId, cancellationToken);
        var now = clock.GetUtcNow();

        switch (booking.Status)
        {
            case BookingStatus.Confirmed or BookingStatus.InProgress or BookingStatus.Completed:
                return PaymentAcceptance.Accepted;
            case BookingStatus.Cancelled:
                return PaymentAcceptance.RefundRequired;
            case BookingStatus.PaymentPending when booking.PaymentDueAtUtc > now:
                break;
            default:
                // Paid after the deadline: keep the booking only if nobody else took the time meanwhile.
                if (await occupancy.ClashesAsync(booking.ProviderId, booking.StartUtc, booking.EndUtc, now, booking.Id, cancellationToken))
                {
                    booking.Status = BookingStatus.Expired;
                    booking.UpdatedAtUtc = now;
                    return PaymentAcceptance.RefundRequired;
                }
                break;
        }

        booking.Status = BookingStatus.Confirmed;
        booking.UpdatedAtUtc = now;
        outbox.Enqueue(BookingEvents.Confirmed, BookingEvents.Describe(booking));
        return PaymentAcceptance.Accepted;
    }

    /// <summary>A failed attempt changes nothing: the consumer may pay again until the deadline.</summary>
    public Task PaymentFailedAsync(Guid bookingId, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>What other modules may ask about bookings. Read-only and free of other modules' contracts.</summary>
internal sealed class BookingDirectory(IBookingStore store, TimeProvider clock) : IBookingDirectory
{
    public async Task<BookingRef?> FindAsync(Guid bookingId, CancellationToken cancellationToken) =>
        (await GetAsync([bookingId], cancellationToken)).GetValueOrDefault(bookingId);

    public async Task<IReadOnlyDictionary<Guid, BookingRef>> GetAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return (await store.GetManyAsync(bookingIds, cancellationToken)).ToDictionary(b => b.Id, b => new BookingRef(
            b.Id, BookingRules.Reference(b.Id), Phase(b.Status, b.PaymentDueAtUtc, now), b.ConsumerUserId, b.ProviderId, b.ServiceName, b.ProviderName,
            b.StartUtc, b.EndUtc, b.TimeZoneId, b.Total, b.Currency));
    }

    private static BookingPhase Phase(BookingStatus status, DateTimeOffset paymentDueAtUtc, DateTimeOffset now) => status switch
    {
        // Unpaid and past the deadline has lost its time, whether or not that was recorded yet.
        BookingStatus.PaymentPending => paymentDueAtUtc > now ? BookingPhase.AwaitingPayment : BookingPhase.Expired,
        BookingStatus.Confirmed => BookingPhase.Confirmed,
        BookingStatus.InProgress => BookingPhase.InProgress,
        BookingStatus.Completed => BookingPhase.Completed,
        BookingStatus.Cancelled => BookingPhase.Cancelled,
        _ => BookingPhase.Expired,
    };
}
