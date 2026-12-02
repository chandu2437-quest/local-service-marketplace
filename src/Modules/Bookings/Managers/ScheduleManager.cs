using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.Configuration;
using Marketplace.Modules.Bookings.DataAccess;
using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Bookings.Managers;

/// <summary>A provider's calendar: working hours, the travel gap between jobs and time off.</summary>
public interface IScheduleManager
{
    Task<ProviderCalendar> GetAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>Replaces the week's working hours and the travel gap.</summary>
    Task<ProviderCalendar> SaveHoursAsync(Guid providerId, int travelBufferMinutes, IReadOnlyList<WorkingWindow>? windows, CancellationToken cancellationToken);
    Task<TimeOff> AddTimeOffAsync(Guid providerId, DateTimeOffset startUtc, DateTimeOffset endUtc, string? reason, CancellationToken cancellationToken);
    Task RemoveTimeOffAsync(Guid timeOffId, CancellationToken cancellationToken);
}

internal sealed class ScheduleManager(
    IBookingStore store, ICurrentActor actor, IAuditLog audit, IOptions<BookingsOptions> options, TimeProvider clock) : IScheduleManager
{
    public async Task<ProviderCalendar> GetAsync(Guid providerId, CancellationToken cancellationToken)
    {
        RequireMember(providerId, forWrite: false);
        return await ReadAsync(providerId, cancellationToken);
    }

    public async Task<ProviderCalendar> SaveHoursAsync(Guid providerId, int travelBufferMinutes, IReadOnlyList<WorkingWindow>? windows, CancellationToken cancellationToken)
    {
        RequireMember(providerId, forWrite: true);
        var week = windows ?? [];
        var errors = new ValidationErrors();
        if (travelBufferMinutes is < 0 or > ScheduleRules.MaxTravelBufferMinutes)
            errors.Add("travelBufferMinutes", $"Must be between 0 and {ScheduleRules.MaxTravelBufferMinutes} minutes.");
        foreach (var (field, message) in ScheduleRules.Validate(week)) errors.Add(field, message);
        errors.ThrowIfAny();

        var schedule = await store.FindScheduleAsync(providerId, cancellationToken);
        if (schedule is null) store.Add(schedule = new ProviderSchedule { ProviderId = providerId });
        schedule.TravelBufferMinutes = travelBufferMinutes;
        foreach (var existing in await store.ListWindowsAsync(providerId, tracked: true, cancellationToken)) store.Remove(existing);
        foreach (var window in week)
            store.Add(new AvailabilityWindow
            {
                Id = Guid.CreateVersion7(), ProviderId = providerId, Day = window.Day, StartMinute = window.StartMinute, EndMinute = window.EndMinute,
            });
        audit.Record("provider.hours_changed", "Provider", providerId.ToString(), data: new { windows = week.Count, travelBufferMinutes });
        await store.SaveAsync(cancellationToken);
        return await ReadAsync(providerId, cancellationToken);
    }

    public async Task<TimeOff> AddTimeOffAsync(Guid providerId, DateTimeOffset startUtc, DateTimeOffset endUtc, string? reason, CancellationToken cancellationToken)
    {
        RequireMember(providerId, forWrite: true);
        var errors = new ValidationErrors().Optional("reason", reason, 200);
        if (endUtc <= startUtc) errors.Add("endUtc", "The end must be after the start.");
        else if (endUtc - startUtc > TimeSpan.FromDays(ScheduleRules.MaxBlockDays)) errors.Add("endUtc", $"Block at most {ScheduleRules.MaxBlockDays} days at a time.");
        if (endUtc <= clock.GetUtcNow()) errors.Add("endUtc", "This time has already passed.");
        errors.ThrowIfAny();

        var block = new TimeBlock
        {
            Id = Guid.CreateVersion7(), ProviderId = providerId, StartUtc = startUtc.ToUniversalTime(), EndUtc = endUtc.ToUniversalTime(),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
        };
        store.Add(block);
        await store.SaveAsync(cancellationToken);
        return new TimeOff(block.Id, block.StartUtc, block.EndUtc, block.Reason);
    }

    public async Task RemoveTimeOffAsync(Guid timeOffId, CancellationToken cancellationToken)
    {
        var block = await store.FindTimeBlockAsync(timeOffId, cancellationToken) ?? throw Errors.NotFound("Time off not found.");
        RequireMember(block.ProviderId, forWrite: true);
        store.Remove(block);
        await store.SaveAsync(cancellationToken);
    }

    private async Task<ProviderCalendar> ReadAsync(Guid providerId, CancellationToken cancellationToken)
    {
        var schedule = await store.FindScheduleAsync(providerId, cancellationToken);
        var windows = await store.ListWindowsAsync(providerId, tracked: false, cancellationToken);
        var blocks = await store.ListTimeBlocksAsync(providerId, clock.GetUtcNow(), cancellationToken);
        return new ProviderCalendar(schedule?.TravelBufferMinutes ?? options.Value.DefaultTravelBufferMinutes,
            [.. windows.Select(w => new WorkingWindow(w.Day, w.StartMinute, w.EndMinute))],
            [.. blocks.Select(b => new TimeOff(b.Id, b.StartUtc, b.EndUtc, b.Reason))]);
    }

    /// <summary>Staff manage availability too (blueprint: "assigned jobs and availability").</summary>
    private void RequireMember(Guid providerId, bool forWrite)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!actor.HasProviderRole(providerId, ProviderRole.Staff) && !(forWrite ? actor.CanWriteAllTenants : actor.CanReadAllTenants)) throw Errors.Forbidden();
    }
}
