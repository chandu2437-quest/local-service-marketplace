using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.Configuration;
using Marketplace.Modules.Bookings.DataAccess;
using Marketplace.Modules.Payments.BusinessObjects;
using Microsoft.Extensions.Options;

namespace Marketplace.UnitTests.Bookings;

public sealed class ScheduleRulesTests
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly SlotRules Rules = new(IntervalMinutes: 30, MinLeadMinutes: 120, MaxAdvanceDays: 60, TravelBufferMinutes: 30);
    // Monday 7 December 2026, 06:00 in Chicago (UTC-6).
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private static readonly WorkingWindow[] NineToNoon = [new(DayOfWeek.Monday, 9 * 60, 12 * 60)];

    private static DateTimeOffset Local(int hour, int minute = 0, int day = 7) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(-6));

    private static string[] Times(IReadOnlyList<WorkingWindow> windows, IReadOnlyList<BusyInterval> busy, int duration = 60, DateTimeOffset? now = null) =>
        [.. ScheduleRules.Slots(Monday, 1, duration, windows, busy, Chicago, now ?? Now, Rules)[0].Slots.Select(s => s.LocalTime)];

    [Fact]
    public void Offers_every_start_that_fits_inside_working_hours()
    {
        Assert.Equal(["09:00", "09:30", "10:00", "10:30", "11:00"], Times(NineToNoon, []));
        Assert.Equal(["09:00"], Times(NineToNoon, [], duration: 180));
        Assert.Empty(Times(NineToNoon, [], duration: 181));
    }

    [Fact]
    public void Slots_are_expressed_in_utc_for_the_providers_local_day()
    {
        var first = ScheduleRules.Slots(Monday, 1, 60, NineToNoon, [], Chicago, Now, Rules)[0].Slots[0];
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 15, 0, 0, TimeSpan.Zero), first.StartUtc);
        Assert.Equal(first.StartUtc.AddMinutes(60), first.EndUtc);
    }

    [Fact]
    public void A_booked_job_blocks_its_time_and_the_travel_gap_on_both_sides()
    {
        // 10:00-11:00 is taken; with a 30 minute gap, a one-hour job cannot start between 08:31 and 11:29.
        var busy = new[] { new BusyInterval(Local(10), Local(11), NeedsBuffer: true) };
        WorkingWindow[] day = [new(DayOfWeek.Monday, 8 * 60, 14 * 60)];
        Assert.Equal(["08:00", "08:30", "11:30", "12:00", "12:30", "13:00"], Times(day, busy));
    }

    [Fact]
    public void Time_off_blocks_only_its_own_span()
    {
        var busy = new[] { new BusyInterval(Local(10), Local(11), NeedsBuffer: false) };
        Assert.Equal(["09:00", "11:00"], Times(NineToNoon, busy));
    }

    [Fact]
    public void Nothing_is_offered_at_short_notice_or_too_far_ahead()
    {
        // At 08:00 local, with two hours' notice, the first start is 10:00.
        Assert.Equal(["10:00", "10:30", "11:00"], Times(NineToNoon, [], now: Local(8)));
        Assert.Empty(Times(NineToNoon, [], now: Now.AddDays(-61)));
    }

    [Fact]
    public void Days_without_working_hours_offer_nothing()
    {
        var days = ScheduleRules.Slots(Monday, 3, 60, NineToNoon, [], Chicago, Now, Rules);
        Assert.Equal([5, 0, 0], days.Select(d => d.Slots.Count));
        Assert.Equal([Monday, Monday.AddDays(1), Monday.AddDays(2)], days.Select(d => d.Date));
    }

    [Fact]
    public void Clock_changes_do_not_produce_times_that_do_not_exist()
    {
        // 8 March 2026: clocks in Chicago jump from 02:00 to 03:00.
        WorkingWindow[] night = [new(DayOfWeek.Sunday, 60, 5 * 60)];
        var slots = ScheduleRules.Slots(new DateOnly(2026, 3, 8), 1, 30, night, [], Chicago, new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), Rules)[0].Slots;
        Assert.Equal(["01:00", "01:30", "03:00", "03:30", "04:00", "04:30"], slots.Select(s => s.LocalTime));
        Assert.Equal(slots.Select(s => s.StartUtc).Distinct().Count(), slots.Count);
    }

    [Fact]
    public void A_chosen_start_must_be_an_offered_time_inside_working_hours()
    {
        Assert.True(ScheduleRules.WithinWorkingHours(Local(9), 180, NineToNoon, Chicago, 30));
        Assert.True(ScheduleRules.WithinWorkingHours(Local(9, 30), 60, NineToNoon, Chicago, 30));
        Assert.False(ScheduleRules.WithinWorkingHours(Local(9, 30), 180, NineToNoon, Chicago, 30));        // would end after hours
        Assert.False(ScheduleRules.WithinWorkingHours(Local(9, 7), 60, NineToNoon, Chicago, 30));          // not on the grid
        Assert.False(ScheduleRules.WithinWorkingHours(Local(9, day: 8), 60, NineToNoon, Chicago, 30));     // Tuesday
        Assert.False(ScheduleRules.WithinWorkingHours(Local(9).AddSeconds(1), 60, NineToNoon, Chicago, 30));
    }

    [Fact]
    public void Working_hours_must_be_ordered_and_must_not_overlap()
    {
        Assert.Empty(ScheduleRules.Validate([new(DayOfWeek.Monday, 480, 720), new(DayOfWeek.Monday, 780, 1020), new(DayOfWeek.Tuesday, 0, 1440)]));
        Assert.Contains(ScheduleRules.Validate([new(DayOfWeek.Monday, 720, 480)]), e => e.Field == "windows[0]");
        Assert.Contains(ScheduleRules.Validate([new(DayOfWeek.Monday, 480, 720), new(DayOfWeek.Monday, 700, 900)]), e => e.Message.Contains("overlap"));
        Assert.Contains(ScheduleRules.Validate([new(DayOfWeek.Monday, 0, 1441)]), e => e.Field == "windows[0]");
    }
}

public sealed class BookingRulesTests
{
    [Theory]
    [InlineData(BookingStatus.PaymentPending, BookingAction.Cancel, BookingActor.Consumer, BookingStatus.Cancelled)]
    [InlineData(BookingStatus.Confirmed, BookingAction.Cancel, BookingActor.Provider, BookingStatus.Cancelled)]
    [InlineData(BookingStatus.Confirmed, BookingAction.Start, BookingActor.Provider, BookingStatus.InProgress)]
    [InlineData(BookingStatus.InProgress, BookingAction.Complete, BookingActor.Provider, BookingStatus.Completed)]
    public void Allowed_moves(BookingStatus from, BookingAction action, BookingActor by, BookingStatus to) =>
        Assert.Equal(to, BookingRules.Next(from, action, by));

    [Theory]
    [InlineData(BookingStatus.Confirmed, BookingAction.Start, BookingActor.Consumer)]      // only the provider starts a job
    [InlineData(BookingStatus.PaymentPending, BookingAction.Start, BookingActor.Provider)] // not before it is paid
    [InlineData(BookingStatus.Confirmed, BookingAction.Complete, BookingActor.Provider)]   // must be started first
    [InlineData(BookingStatus.InProgress, BookingAction.Cancel, BookingActor.Consumer)]    // too late to cancel
    [InlineData(BookingStatus.Completed, BookingAction.Cancel, BookingActor.Staff)]
    [InlineData(BookingStatus.Cancelled, BookingAction.Cancel, BookingActor.Consumer)]
    [InlineData(BookingStatus.Expired, BookingAction.Start, BookingActor.Provider)]
    public void Refused_moves(BookingStatus from, BookingAction action, BookingActor by) =>
        Assert.Null(BookingRules.Next(from, action, by));

    [Fact]
    public void A_consumer_is_refunded_only_when_cancelling_early_enough()
    {
        var start = new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);
        Assert.True(BookingRules.RefundsOnCancel(BookingActor.Consumer, start, start.AddHours(-24), 24));
        Assert.False(BookingRules.RefundsOnCancel(BookingActor.Consumer, start, start.AddHours(-23), 24));
        Assert.True(BookingRules.RefundsOnCancel(BookingActor.Provider, start, start.AddHours(-1), 24));
        Assert.True(BookingRules.RefundsOnCancel(BookingActor.Staff, start, start.AddHours(-1), 24));
    }

    [Fact]
    public void Only_live_bookings_occupy_time()
    {
        Assert.Equal([BookingStatus.PaymentPending, BookingStatus.Confirmed, BookingStatus.InProgress],
            Enum.GetValues<BookingStatus>().Where(BookingRules.OccupiesTime));
    }

    [Fact]
    public void The_reference_is_short_and_stable() =>
        Assert.Equal("BK-9B6C1D0E", BookingRules.Reference(new Guid("019ae2c1-7b3a-7d55-9c1e-4f2a9b6c1d0e")));
}

public sealed class PaymentRulesTests
{
    [Theory]
    [InlineData(PaymentStatus.Pending, ProcessorEventTypes.PaymentSucceeded, true)]
    [InlineData(PaymentStatus.Failed, ProcessorEventTypes.PaymentSucceeded, true)]   // a retry after a declined card
    [InlineData(PaymentStatus.Pending, ProcessorEventTypes.PaymentFailed, true)]
    [InlineData(PaymentStatus.Paid, ProcessorEventTypes.PaymentFailed, false)]       // a late "failed" must not undo a payment
    [InlineData(PaymentStatus.Paid, ProcessorEventTypes.PaymentSucceeded, false)]    // never charged twice
    [InlineData(PaymentStatus.Refunded, ProcessorEventTypes.PaymentSucceeded, false)]
    [InlineData(PaymentStatus.Pending, "customer.created", false)]
    public void Events_apply_only_when_they_still_make_sense(PaymentStatus current, string type, bool applies) =>
        Assert.Equal(applies, PaymentRules.Applies(current, type));
}

public sealed class AddressProtectorTests
{
    private static AddressProtector Protector(byte fill = 7) =>
        new(Options.Create(new BookingsOptions { AddressEncryptionKey = Convert.ToBase64String(Enumerable.Repeat(fill, 32).ToArray()) }));

    private static readonly PrivateBookingDetails Details =
        new(new ServiceAddress("12 Example Street", "Apt 4", "Irving", "TX", "75038"), "Gate code 0000 (fictional)");

    [Fact]
    public void Round_trips_and_never_stores_the_address_in_the_clear()
    {
        var stored = Protector().Protect(Details);
        Assert.Equal(Details, Protector().Unprotect(stored));
        Assert.DoesNotContain("Example Street", System.Text.Encoding.UTF8.GetString(stored));
        // A fresh nonce each time: the same address never produces the same bytes.
        Assert.NotEqual(stored, Protector().Protect(Details));
    }

    [Fact]
    public void Cannot_be_read_with_another_key_or_after_tampering()
    {
        var stored = Protector().Protect(Details);
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => Protector(fill: 8).Unprotect(stored));
        stored[^1] ^= 1;
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => Protector().Unprotect(stored));
    }

    [Fact]
    public void Staff_can_settle_what_the_two_sides_left_open()
    {
        Assert.Equal(BookingStatus.Cancelled, BookingRules.Next(BookingStatus.InProgress, BookingAction.Cancel, BookingActor.Staff));
        Assert.Null(BookingRules.Next(BookingStatus.InProgress, BookingAction.Cancel, BookingActor.Consumer));
        Assert.Null(BookingRules.Next(BookingStatus.InProgress, BookingAction.Cancel, BookingActor.Provider));
        Assert.Equal(BookingStatus.Completed, BookingRules.Next(BookingStatus.Confirmed, BookingAction.Complete, BookingActor.Staff));
        Assert.Equal(BookingStatus.Completed, BookingRules.Next(BookingStatus.InProgress, BookingAction.Complete, BookingActor.Staff));
        Assert.Null(BookingRules.Next(BookingStatus.Confirmed, BookingAction.Complete, BookingActor.Provider));
        Assert.Null(BookingRules.Next(BookingStatus.PaymentPending, BookingAction.Complete, BookingActor.Staff));
        Assert.Null(BookingRules.Next(BookingStatus.Completed, BookingAction.Cancel, BookingActor.Staff));
        Assert.Null(BookingRules.Next(BookingStatus.Confirmed, BookingAction.Start, BookingActor.Staff));
    }

    [Fact]
    public void Staff_are_shown_the_bookings_that_need_a_look()
    {
        var now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        BookingAttention For(BookingStatus status, double endHoursAgo, double updatedDaysAgo = 0) =>
            BookingRules.Attention(status, now.AddHours(-endHoursAgo), now.AddDays(-updatedDaysAgo), now);

        Assert.Equal(BookingAttention.AwaitingPayment, For(BookingStatus.PaymentPending, -48));
        Assert.Equal(BookingAttention.None, For(BookingStatus.Confirmed, -1));
        Assert.Equal(BookingAttention.NotStarted, For(BookingStatus.Confirmed, 0));
        Assert.Equal(BookingAttention.None, For(BookingStatus.InProgress, 11));
        Assert.Equal(BookingAttention.NotCompleted, For(BookingStatus.InProgress, 12));
        Assert.Equal(BookingAttention.RecentlyCancelled, For(BookingStatus.Cancelled, 0, updatedDaysAgo: 14));
        Assert.Equal(BookingAttention.None, For(BookingStatus.Cancelled, 0, updatedDaysAgo: 15));
        Assert.Equal(BookingAttention.None, For(BookingStatus.Completed, 100));
        Assert.Equal(BookingAttention.None, For(BookingStatus.Expired, 100));
    }

    [Theory]
    [InlineData("BK-1A2B3C4D", "1A2B3C4D")]
    [InlineData(" bk-1a2b3c4d ", "1A2B3C4D")]
    [InlineData("1a2b3c4d", "1A2B3C4D")]
    [InlineData("BK-1A2B3C4", null)]
    [InlineData("BK-1A2B3C4Z", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_search_text_is_read_as_a_booking_reference(string? search, string? tail) =>
        Assert.Equal(tail, BookingRules.ReferenceTail(search));

    [Theory]
    [InlineData(10000, 0, 800, 800, 9200)]
    [InlineData(10000, 2500, 800, 600, 6900)]
    [InlineData(10000, 10000, 800, 0, 0)]
    [InlineData(10000, 12000, 800, 0, 0)]
    [InlineData(9995, 0, 800, 800, 9195)] // 799.6 rounds to 800
    [InlineData(10000, 0, 0, 0, 10000)]
    public void A_finished_job_is_split_into_commission_and_the_providers_share(long total, long refunded, int basisPoints, long commission, long share) =>
        Assert.Equal((commission, share), BookingRules.Earnings(total, refunded, basisPoints));
}
