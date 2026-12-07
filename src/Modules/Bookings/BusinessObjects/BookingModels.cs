using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Bookings.BusinessObjects;

/// <summary>
/// Where a booking stands. A chosen time starts as a hold; the booking exists from the
/// moment payment is asked for. The payment has its own, separate status.
/// </summary>
public enum BookingStatus
{
    /// <summary>Created and waiting for the processor to confirm payment.</summary>
    PaymentPending = 0,
    /// <summary>Paid; the time belongs to this consumer.</summary>
    Confirmed = 1,
    /// <summary>The provider has started the job.</summary>
    InProgress = 2,
    Completed = 3,
    /// <summary>Payment did not arrive in time; the time was released.</summary>
    Expired = 4,
    Cancelled = 5,
}

public enum HoldStatus
{
    Active = 0,
    /// <summary>Turned into a booking.</summary>
    Converted = 1,
    Released = 2,
}

public enum BookingActor { Consumer, Provider, Staff }

public enum BookingAction { Cancel, Start, Complete }

/// <summary>Why platform staff should look at a booking.</summary>
public enum BookingAttention
{
    None = 0,
    /// <summary>Created and not paid yet; its time is still reserved.</summary>
    AwaitingPayment = 1,
    /// <summary>Paid, its time has passed and the provider never started it: possibly nobody came.</summary>
    NotStarted = 2,
    /// <summary>Started and still not finished long after its end.</summary>
    NotCompleted = 3,
    RecentlyCancelled = 4,
}

/// <summary>What platform staff filter the booking list by.</summary>
/// <param name="Search">A booking reference (BK-1A2B3C4D) or id.</param>
public sealed record StaffBookingQuery(BookingStatus? Status, BookingAttention? Attention, bool AttentionOnly, Guid? ProviderId, string? Search, int? Limit);

/// <summary>A booking as platform staff see it: with who booked, so both sides can be contacted.</summary>
public sealed record StaffBookingView(BookingView Booking, BookingAttention Attention, string ConsumerName, string ConsumerEmail);

public static class BookingErrorCodes
{
    public const string SlotUnavailable = "booking.slot_unavailable";
    public const string QuoteExpired = "booking.quote_expired";
    public const string HoldExpired = "booking.hold_expired";
    public const string NotBookable = "booking.not_bookable";
    public const string InvalidTransition = "booking.invalid_transition";
}

public static class BookingRules
{
    public const int MaxAddressLineLength = 200;
    public const int MaxInstructionsLength = 1000;
    public const int MaxReasonLength = 500;
    public const int MaxIdempotencyKeyLength = 100;

    /// <summary>Statuses in which a booking occupies its provider's time.</summary>
    public static bool OccupiesTime(BookingStatus status) =>
        status is BookingStatus.PaymentPending or BookingStatus.Confirmed or BookingStatus.InProgress;

    /// <summary>The status an action leads to, or null when that person may not do it now.</summary>
    public static BookingStatus? Next(BookingStatus current, BookingAction action, BookingActor by) => (current, action, by) switch
    {
        (BookingStatus.PaymentPending or BookingStatus.Confirmed, BookingAction.Cancel, _) => BookingStatus.Cancelled,
        // Staff settle what the two sides left open: a job that was started but went wrong, or one nobody closed.
        (BookingStatus.InProgress, BookingAction.Cancel, BookingActor.Staff) => BookingStatus.Cancelled,
        (BookingStatus.Confirmed, BookingAction.Start, BookingActor.Provider) => BookingStatus.InProgress,
        (BookingStatus.InProgress, BookingAction.Complete, BookingActor.Provider) => BookingStatus.Completed,
        (BookingStatus.Confirmed or BookingStatus.InProgress, BookingAction.Complete, BookingActor.Staff) => BookingStatus.Completed,
        _ => null,
    };

    /// <summary>How long after its end a started job may stay open before staff are shown it.</summary>
    public const int NotCompletedAfterHours = 12;
    public const int RecentlyCancelledDays = 14;

    /// <summary>Why staff should look at a booking now; None for the ordinary ones.</summary>
    /// <param name="status">The status as it reads now (an unpaid booking past its deadline is Expired).</param>
    public static BookingAttention Attention(BookingStatus status, DateTimeOffset endUtc, DateTimeOffset updatedAtUtc, DateTimeOffset now) => status switch
    {
        BookingStatus.PaymentPending => BookingAttention.AwaitingPayment,
        BookingStatus.Confirmed when endUtc <= now => BookingAttention.NotStarted,
        BookingStatus.InProgress when endUtc.AddHours(NotCompletedAfterHours) <= now => BookingAttention.NotCompleted,
        BookingStatus.Cancelled when updatedAtUtc >= now.AddDays(-RecentlyCancelledDays) => BookingAttention.RecentlyCancelled,
        _ => BookingAttention.None,
    };

    /// <summary>
    /// What a finished job brings in: the marketplace's commission and the provider's share
    /// of what the customer paid and was not refunded. Commission is rounded to the cent.
    /// </summary>
    public static (long Commission, long ProviderShare) Earnings(long total, long refunded, int commissionBasisPoints)
    {
        var kept = Math.Max(0, total - refunded);
        var commission = (long)Math.Round(kept * commissionBasisPoints / 10_000m, MidpointRounding.AwayFromZero);
        return (commission, kept - commission);
    }

    /// <summary>The hexadecimal tail of a booking id a search text stands for ("BK-1A2B3C4D"); null when it is not a reference.</summary>
    public static string? ReferenceTail(string? search)
    {
        var text = search?.Trim() ?? "";
        if (text.StartsWith("BK-", StringComparison.OrdinalIgnoreCase)) text = text[3..];
        return text.Length == 8 && text.All(Uri.IsHexDigit) ? text.ToUpperInvariant() : null;
    }

    /// <summary>
    /// Whether a cancellation returns the payment. Providers and staff always trigger a full
    /// refund; a consumer does when cancelling early enough.
    /// </summary>
    public static bool RefundsOnCancel(BookingActor by, DateTimeOffset startUtc, DateTimeOffset now, int freeCancellationHours) =>
        by != BookingActor.Consumer || startUtc - now >= TimeSpan.FromHours(freeCancellationHours);

    /// <summary>A reference people can read out, derived from the booking id.</summary>
    public static string Reference(Guid bookingId) => $"BK-{bookingId.ToString("N")[^8..].ToUpperInvariant()}";

    public static void ValidateAddress(ServiceAddress? address, ValidationErrors errors)
    {
        if (address is null)
        {
            errors.Add("address", "Enter the address where the service is needed.");
            return;
        }
        errors.Required("address.line1", address.Line1, MaxAddressLineLength)
            .Optional("address.line2", address.Line2, MaxAddressLineLength)
            .Required("address.city", address.City, 100)
            .Required("address.region", address.Region, 100)
            .Required("address.postalCode", address.PostalCode, 20);
    }
}

/// <summary>Where the job takes place. Private: stored encrypted and shown to the provider only once the booking is confirmed.</summary>
public sealed record ServiceAddress(string? Line1, string? Line2, string? City, string? Region, string? PostalCode);

public sealed record HoldInfo(Guid Id, Guid QuoteId, Guid ProviderId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, DateTimeOffset ExpiresAtUtc, HoldStatus Status);

public sealed record NewBooking(Guid HoldId, ServiceAddress? Address, string? AccessInstructions, string? IdempotencyKey);

/// <summary>A booking as its consumer, the provider's members or staff see it.</summary>
/// <param name="Address">Null for the provider until the booking is confirmed.</param>
public sealed record BookingView(
    Guid Id, string Reference, BookingStatus Status, Guid QuoteId, Guid ServiceId, Guid ProviderId, Guid ConsumerUserId,
    string ServiceName, string ProviderName, string TimeZoneId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int DurationMinutes,
    long Total, string Currency, DateTimeOffset CreatedAtUtc, DateTimeOffset? PaymentDueAtUtc,
    ServiceAddress? Address, string? AccessInstructions, string? CancellationReason, bool CanCancel, bool CancelRefunds,
    PaymentStatus? PaymentStatus, long RefundedAmount, string RowVersion);

public sealed record ServiceAvailability(
    bool Bookable, string? NotBookableReason, string TimeZoneId, int DurationMinutes, IReadOnlyList<SlotDay> Days);

public sealed record ProviderCalendar(int TravelBufferMinutes, IReadOnlyList<WorkingWindow> Windows, IReadOnlyList<TimeOff> TimeOff);

public sealed record TimeOff(Guid Id, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string? Reason);

/// <summary>How a provider is doing, for its dashboard. Amounts are minor units.</summary>
/// <param name="EarnedThisMonth">The provider's share of jobs completed this month: paid, less refunds and commission. Not a payout.</param>
/// <param name="PricesSaved">Prices customers saved for this provider's services in the last 30 days.</param>
public sealed record ProviderSummary(
    Guid ProviderId, string TimeZoneId, string Currency, int JobsToday, DateTimeOffset? NextJobUtc,
    int CompletedThisMonth, long EarnedThisMonth, long CommissionThisMonth,
    int PricesSaved, int Booked, int Completed, int Cancelled);

/// <summary>One calendar month (UTC) of the marketplace's money and jobs.</summary>
/// <param name="Charged">Taken from customers that month, by the ledger.</param>
/// <param name="Commission">The marketplace's commission on jobs completed that month.</param>
public sealed record RevenueMonth(DateOnly Month, long Charged, long Refunded, int CompletedJobs, long Commission, long ProviderShare, int CancelledBookings);

public sealed record RevenueReport(string Currency, IReadOnlyList<RevenueMonth> Months, int CompletedJobsEver);
