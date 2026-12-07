namespace Marketplace.SharedKernel.ModuleContracts;

/// <summary>Where a booking stands, as other modules may know it.</summary>
public enum BookingPhase
{
    AwaitingPayment = 0,
    Confirmed = 1,
    InProgress = 2,
    Completed = 3,
    Expired = 4,
    Cancelled = 5,
}

/// <summary>A booking as other modules may know it. Never the service address.</summary>
public sealed record BookingRef(
    Guid Id, string Reference, BookingPhase Phase, Guid ConsumerUserId, Guid ProviderId, string ServiceName, string ProviderName,
    DateTimeOffset StartUtc, DateTimeOffset EndUtc, string TimeZoneId, long Total, string Currency);

/// <summary>
/// Implemented by the Bookings module; lets other modules look bookings up. Trusted and
/// unfiltered: the caller decides who may see the answer.
/// </summary>
public interface IBookingDirectory
{
    Task<BookingRef?> FindAsync(Guid bookingId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, BookingRef>> GetAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken);
}
