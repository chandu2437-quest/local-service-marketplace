using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.DataObjects;

namespace Marketplace.Modules.Bookings.Managers;

/// <summary>
/// The events bookings put in the outbox. Payloads carry what a notification needs to say
/// (names, time, reference) and never the service address or access instructions.
/// </summary>
public static class BookingEvents
{
    public const string Confirmed = "booking.confirmed";
    public const string Cancelled = "booking.cancelled";
    public const string Completed = "booking.completed";

    public static object Describe(Booking booking, string? by = null) => new
    {
        bookingId = booking.Id, quoteId = booking.QuoteId, providerId = booking.ProviderId, consumerUserId = booking.ConsumerUserId,
        reference = BookingRules.Reference(booking.Id), serviceName = booking.ServiceName, providerName = booking.ProviderName,
        startUtc = booking.StartUtc, timeZoneId = booking.TimeZoneId, by,
    };
}
