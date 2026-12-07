using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.DataAccess;
using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.Modules.Payments.Managers;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Bookings.Managers;

/// <summary>
/// Basic analytics (ADR 0013): figures worked out from bookings and the payment ledger when
/// asked for, so they always agree with the records they summarise. Nothing is stored.
/// </summary>
public interface IReportManager
{
    /// <summary>How a provider is doing: today, this month and the last 30 days. Members of the provider and platform staff.</summary>
    Task<ProviderSummary> GetProviderSummaryAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>The marketplace's money and jobs by calendar month (UTC), newest first. Admin and support.</summary>
    Task<RevenueReport> GetRevenueAsync(int? months, CancellationToken cancellationToken);
}

internal sealed class ReportManager(
    IBookingStore store, IPaymentManager payments, IQuoteManager quotes, IProviderDirectory providers, IPricingManager pricing,
    ICurrentActor actor, TimeProvider clock) : IReportManager
{
    private const int FunnelDays = 30;
    private const int MaxMonths = 24;

    public async Task<ProviderSummary> GetProviderSummaryAsync(Guid providerId, CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!actor.HasProviderRole(providerId, ProviderRole.Staff) && !actor.CanReadAllTenants) throw Errors.Forbidden();
        var provider = await providers.FindAsync(providerId, cancellationToken) ?? throw Errors.NotFound("Provider not found.");

        // "Today" and "this month" are the provider's own, in the time zone it works in.
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(provider.TimeZoneId, out var found) ? found : TimeZoneInfo.Utc;
        var now = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(now, zone);
        DateTimeOffset LocalMidnight(DateTime date) => new(date, zone.GetUtcOffset(date));
        var today = LocalMidnight(local.Date);
        var month = LocalMidnight(new DateTime(local.Year, local.Month, 1));
        var since = now.AddDays(-FunnelDays);

        var todays = await store.ListJobsAsync(providerId, today, today.AddDays(1), cancellationToken);
        var upcoming = await store.ListJobsAsync(providerId, now, now.AddDays(90), cancellationToken);
        var completedThisMonth = await store.ListChangedAsync(providerId, BookingStatus.Completed, month, now.AddSeconds(1), cancellationToken);
        var (commission, share) = await EarningsAsync(completedThisMonth, cancellationToken);

        return new ProviderSummary(providerId, provider.TimeZoneId, pricing.Currency, todays.Count,
            upcoming.FirstOrDefault(b => b.Status == BookingStatus.Confirmed)?.StartUtc,
            completedThisMonth.Count, share, commission,
            await quotes.CountForProviderAsync(providerId, since, cancellationToken),
            await store.CountBookedAsync(providerId, since, cancellationToken),
            (await store.ListChangedAsync(providerId, BookingStatus.Completed, since, now.AddSeconds(1), cancellationToken)).Count,
            (await store.ListChangedAsync(providerId, BookingStatus.Cancelled, since, now.AddSeconds(1), cancellationToken)).Count);
    }

    public async Task<RevenueReport> GetRevenueAsync(int? months, CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();

        var count = Math.Clamp(months ?? 6, 1, MaxMonths);
        var now = clock.GetUtcNow();
        var thisMonth = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var first = thisMonth.AddMonths(-(count - 1));
        var ledger = (await payments.SumLedgerByMonthAsync(first, cancellationToken)).ToDictionary(m => m.Month);
        var completed = await store.ListChangedAsync(null, BookingStatus.Completed, first, now.AddSeconds(1), cancellationToken);
        var cancelled = await store.ListChangedAsync(null, BookingStatus.Cancelled, first, now.AddSeconds(1), cancellationToken);
        var refunded = await RefundedAsync(completed, cancellationToken);
        static DateOnly MonthOf(DateTimeOffset at) => new(at.UtcDateTime.Year, at.UtcDateTime.Month, 1);

        var rows = new List<RevenueMonth>();
        for (var start = thisMonth; start >= first; start = start.AddMonths(-1))
        {
            var key = MonthOf(start);
            var done = completed.Where(b => MonthOf(b.UpdatedAtUtc) == key).ToList();
            var earnings = done.Select(b => BookingRules.Earnings(b.Total, refunded.GetValueOrDefault(b.Id), b.CommissionBasisPoints)).ToList();
            var money = ledger.GetValueOrDefault(key);
            rows.Add(new RevenueMonth(key, money?.Charged ?? 0, money?.Refunded ?? 0, done.Count,
                earnings.Sum(e => e.Commission), earnings.Sum(e => e.ProviderShare), cancelled.Count(b => MonthOf(b.UpdatedAtUtc) == key)));
        }
        return new RevenueReport(pricing.Currency, rows, await store.CountByStatusAsync(BookingStatus.Completed, cancellationToken));
    }

    private async Task<(long Commission, long ProviderShare)> EarningsAsync(IReadOnlyList<Booking> completed, CancellationToken cancellationToken)
    {
        var refunded = await RefundedAsync(completed, cancellationToken);
        var earnings = completed.Select(b => BookingRules.Earnings(b.Total, refunded.GetValueOrDefault(b.Id), b.CommissionBasisPoints)).ToList();
        return (earnings.Sum(e => e.Commission), earnings.Sum(e => e.ProviderShare));
    }

    private async Task<IReadOnlyDictionary<Guid, long>> RefundedAsync(IReadOnlyList<Booking> bookings, CancellationToken cancellationToken) =>
        (await payments.GetForBookingsAsync([.. bookings.Select(b => b.Id)], cancellationToken)).ToDictionary(p => p.Key, p => p.Value.RefundedAmount);
}
