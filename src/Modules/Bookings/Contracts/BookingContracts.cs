using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Payments.BusinessObjects;

namespace Marketplace.Modules.Bookings.Contracts;

/// <param name="LocalTime">The start as the provider's clock shows it, for example "09:30".</param>
public sealed record SlotResponse(DateTimeOffset StartUtc, DateTimeOffset EndUtc, string LocalTime);

public sealed record SlotDayResponse(DateOnly Date, IReadOnlyList<SlotResponse> Slots);

/// <param name="NotBookableReason">Why no times are offered, when <c>Bookable</c> is false.</param>
/// <param name="TimeZoneId">IANA time zone the dates and local times are in.</param>
public sealed record ServiceAvailabilityResponse(
    bool Bookable, string? NotBookableReason, string TimeZoneId, int DurationMinutes, IReadOnlyList<SlotDayResponse> Days);

public sealed record CreateHoldRequest(Guid QuoteId, DateTimeOffset StartUtc);

public sealed record HoldResponse(Guid Id, Guid QuoteId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, DateTimeOffset ExpiresAtUtc, HoldStatus Status);

/// <summary>Where the job takes place. Stored encrypted.</summary>
public sealed record AddressDto(string? Line1, string? Line2, string? City, string? Region, string? PostalCode);

public sealed record CreateBookingRequest(Guid HoldId, AddressDto? Address, string? AccessInstructions);

/// <summary>Amounts are integer minor units in <c>Currency</c>.</summary>
/// <param name="Address">Null for the provider until the booking is confirmed.</param>
/// <param name="PaymentDueAtUtc">Until when an unpaid booking keeps its time; null once paid or closed.</param>
/// <param name="CancelRefunds">Whether cancelling now would return the payment in full.</param>
public sealed record BookingResponse(
    Guid Id, string Reference, BookingStatus Status, Guid QuoteId, Guid ServiceId, Guid ProviderId,
    string ServiceName, string ProviderName, string TimeZoneId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int DurationMinutes,
    long Total, string Currency, DateTimeOffset CreatedAtUtc, DateTimeOffset? PaymentDueAtUtc,
    AddressDto? Address, string? AccessInstructions, string? CancellationReason, bool CanCancel, bool CancelRefunds,
    PaymentStatus? PaymentStatus, long RefundedAmount);

public sealed record CancelBookingRequest(string? Reason);

/// <summary>A booking as platform staff see it.</summary>
/// <param name="Attention">Why staff should look at it now; None for ordinary bookings.</param>
public sealed record StaffBookingResponse(BookingResponse Booking, BookingAttention Attention, string ConsumerName, string ConsumerEmail);

public sealed record CompleteBookingAsStaffRequest(string? Reason);

/// <summary>Working hours on one weekday in the provider's local time, as minutes from midnight.</summary>
public sealed record WorkingWindowDto(DayOfWeek Day, int StartMinute, int EndMinute);

public sealed record TimeOffResponse(Guid Id, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string? Reason);

public sealed record ProviderCalendarResponse(int TravelBufferMinutes, IReadOnlyList<WorkingWindowDto> Windows, IReadOnlyList<TimeOffResponse> TimeOff);

public sealed record SaveHoursRequest(int TravelBufferMinutes, IReadOnlyList<WorkingWindowDto>? Windows);

public sealed record AddTimeOffRequest(DateTimeOffset StartUtc, DateTimeOffset EndUtc, string? Reason);

/// <summary>How a provider is doing. Amounts are integer minor units in <c>Currency</c>.</summary>
/// <param name="EarnedThisMonth">The provider's share of jobs completed this month (paid, less refunds and commission). Not a payout.</param>
/// <param name="PricesSaved">Prices customers saved for this provider's services in the last 30 days.</param>
/// <param name="Booked">Paid bookings made in the last 30 days.</param>
public sealed record ProviderDashboardResponse(
    Guid ProviderId, string TimeZoneId, string Currency, int JobsToday, DateTimeOffset? NextJobUtc,
    int CompletedThisMonth, long EarnedThisMonth, long CommissionThisMonth,
    int PricesSaved, int Booked, int Completed, int Cancelled);

/// <param name="Month">First day of the calendar month (UTC).</param>
/// <param name="Charged">Taken from customers that month, by the ledger.</param>
/// <param name="Commission">The marketplace's commission on jobs completed that month.</param>
public sealed record RevenueMonthResponse(DateOnly Month, long Charged, long Refunded, int CompletedJobs, long Commission, long ProviderShare, int CancelledBookings);

public sealed record RevenueReportResponse(string Currency, IReadOnlyList<RevenueMonthResponse> Months, int CompletedJobsEver);
