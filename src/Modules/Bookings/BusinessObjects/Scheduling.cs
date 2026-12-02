namespace Marketplace.Modules.Bookings.BusinessObjects;

/// <summary>Working hours on one weekday, in the provider's local time. Minutes from midnight.</summary>
public sealed record WorkingWindow(DayOfWeek Day, int StartMinute, int EndMinute);

/// <summary>A stretch of time that is already taken (a booking, a hold or time off). UTC.</summary>
public readonly record struct BusyInterval(DateTimeOffset StartUtc, DateTimeOffset EndUtc, bool NeedsBuffer);

public sealed record Slot(DateTimeOffset StartUtc, DateTimeOffset EndUtc, string LocalTime);

public sealed record SlotDay(DateOnly Date, IReadOnlyList<Slot> Slots);

public sealed record SlotRules(int IntervalMinutes, int MinLeadMinutes, int MaxAdvanceDays, int TravelBufferMinutes);

public static class ScheduleRules
{
    public const int MaxWindowsPerDay = 4;
    public const int MaxTravelBufferMinutes = 240;
    public const int MaxBlockDays = 60;

    /// <summary>Problems with a week of working hours, keyed for validation errors. Empty when fine.</summary>
    public static IEnumerable<(string Field, string Message)> Validate(IReadOnlyList<WorkingWindow> windows)
    {
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (!Enum.IsDefined(window.Day)) yield return ($"windows[{i}].day", "Unknown day.");
            if (window.StartMinute < 0 || window.EndMinute > 24 * 60 || window.StartMinute >= window.EndMinute)
                yield return ($"windows[{i}]", "The end time must be after the start time.");
        }
        foreach (var day in windows.GroupBy(w => w.Day))
        {
            if (day.Count() > MaxWindowsPerDay) yield return ("windows", $"At most {MaxWindowsPerDay} time ranges per day.");
            var ordered = day.OrderBy(w => w.StartMinute).ToList();
            for (var i = 1; i < ordered.Count; i++)
                if (ordered[i].StartMinute < ordered[i - 1].EndMinute)
                    yield return ("windows", $"The time ranges on {day.Key} overlap.");
        }
    }

    /// <summary>
    /// Two jobs clash when they overlap once the travel gap is added between them. Time off
    /// needs no gap around it.
    /// </summary>
    public static bool Clashes(DateTimeOffset startUtc, DateTimeOffset endUtc, BusyInterval busy, int travelBufferMinutes)
    {
        var gap = busy.NeedsBuffer ? TimeSpan.FromMinutes(travelBufferMinutes) : TimeSpan.Zero;
        return startUtc < busy.EndUtc + gap && busy.StartUtc < endUtc + gap;
    }

    /// <summary>True when the start is one of the offered start times of a working window and the job ends inside it.</summary>
    public static bool WithinWorkingHours(DateTimeOffset startUtc, int durationMinutes, IReadOnlyList<WorkingWindow> windows, TimeZoneInfo zone, int intervalMinutes)
    {
        var local = TimeZoneInfo.ConvertTime(startUtc, zone);
        var startMinute = local.Hour * 60 + local.Minute;
        return local is { Second: 0, Millisecond: 0 } && windows.Any(w =>
            w.Day == local.DayOfWeek && startMinute >= w.StartMinute && startMinute + durationMinutes <= w.EndMinute
            && (startMinute - w.StartMinute) % intervalMinutes == 0);
    }

    /// <summary>
    /// The start times a consumer can choose on each requested local day: inside working
    /// hours, not too soon, not too far ahead and clear of everything already taken.
    /// </summary>
    public static IReadOnlyList<SlotDay> Slots(
        DateOnly from, int days, int durationMinutes, IReadOnlyList<WorkingWindow> windows, IReadOnlyList<BusyInterval> busy,
        TimeZoneInfo zone, DateTimeOffset now, SlotRules rules)
    {
        var earliest = now.AddMinutes(rules.MinLeadMinutes);
        var latest = now.AddDays(rules.MaxAdvanceDays);
        var result = new List<SlotDay>();
        for (var offset = 0; offset < days; offset++)
        {
            var date = from.AddDays(offset);
            var slots = new List<Slot>();
            foreach (var window in windows.Where(w => w.Day == date.DayOfWeek).OrderBy(w => w.StartMinute))
            {
                for (var minute = window.StartMinute; minute + durationMinutes <= window.EndMinute; minute += rules.IntervalMinutes)
                {
                    var local = date.ToDateTime(new TimeOnly(minute / 60, minute % 60), DateTimeKind.Unspecified);
                    // Skip wall-clock times that do not exist or are ambiguous when clocks change.
                    if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local)) continue;
                    var start = new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
                    var end = start.AddMinutes(durationMinutes);
                    if (start < earliest || start > latest) continue;
                    if (busy.Any(b => Clashes(start, end, b, rules.TravelBufferMinutes))) continue;
                    slots.Add(new Slot(start, end, $"{minute / 60:00}:{minute % 60:00}"));
                }
            }
            result.Add(new SlotDay(date, slots));
        }
        return result;
    }
}
