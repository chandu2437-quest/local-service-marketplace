using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Marketplace.Modules.Payments.DataAccess;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.Modules.Payments.ExternalServices;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.Managers;

/// <summary>
/// Reconciliation (ADR 0012): checks that every payment agrees with its ledger lines, with
/// its booking and with the processor's own record. It only reports; people decide what to
/// do about a finding. Each run replaces the findings of the one before.
/// </summary>
public interface IReconciliationManager
{
    /// <summary>Runs now. An admin, or the scheduled background run.</summary>
    Task<ReconciliationOverview> RunAsync(CancellationToken cancellationToken);
    /// <summary>The latest run with its findings, and the runs before it. Admin and support.</summary>
    Task<ReconciliationOverview> GetOverviewAsync(CancellationToken cancellationToken);
}

internal sealed class ReconciliationManager(
    IPaymentOperationsStore store, IPaymentProcessor processor, IBookingDirectory bookings, ICurrentActor actor, IAuditLog audit,
    IOptions<PaymentsOptions> options, TimeProvider clock, ILogger<ReconciliationManager> logger) : IReconciliationManager
{
    /// <summary>The most payments one run checks; more than a pilot produces in its window.</summary>
    public const int MaxPaymentsPerRun = 2000;
    private const int RecentRuns = 10;

    public async Task<ReconciliationOverview> RunAsync(CancellationToken cancellationToken)
    {
        if (!actor.IsSystem && actor.PlatformRole != PlatformRole.Admin) throw actor.IsAuthenticated ? Errors.Forbidden() : Errors.Unauthenticated();

        var started = clock.GetUtcNow();
        // What the last run found stays under watch until a run finds it right again.
        var previous = await store.FindLatestRunAsync(cancellationToken);
        var watched = previous is null ? [] : (await store.ListFindingsAsync(previous.Id, cancellationToken)).Select(f => f.PaymentId).Distinct().ToArray();
        var payments = await store.ListForReconciliationAsync(
            started.AddDays(-options.Value.ReconciliationWindowDays), watched, MaxPaymentsPerRun + 1, cancellationToken);
        var truncated = payments.Count > MaxPaymentsPerRun;
        if (truncated) payments = [.. payments.Take(MaxPaymentsPerRun)];

        var ledger = await store.SumLedgerAsync([.. payments.Select(p => p.Id)], cancellationToken);
        var booked = await bookings.GetAsync([.. payments.Select(p => p.BookingId)], cancellationToken);

        var run = new ReconciliationRun
        {
            Id = Guid.CreateVersion7(), StartedAtUtc = started, Trigger = actor.IsSystem ? "schedule" : "manual",
            PaymentsChecked = payments.Count, Truncated = truncated, Currency = payments.FirstOrDefault()?.Currency ?? "",
        };
        foreach (var payment in payments)
        {
            var sums = ledger.GetValueOrDefault(payment.Id);
            var state = await AskProcessorAsync(payment, run, cancellationToken);
            var facts = new PaymentFacts(payment.Id, payment.BookingId, payment.Status, payment.Amount, payment.RefundedAmount, payment.Currency, sums.Charged, sums.Refunded);
            foreach (var finding in ReconciliationRules.Check(facts, booked.GetValueOrDefault(payment.BookingId)?.Phase, state))
            {
                store.Add(new ReconciliationFinding
                {
                    Id = Guid.CreateVersion7(), RunId = run.Id, PaymentId = payment.Id, BookingId = payment.BookingId, Kind = finding.Kind, Detail = finding.Detail,
                });
                run.FindingCount++;
            }
            run.ChargedTotal += sums.Charged;
            run.RefundedTotal += sums.Refunded;
        }
        run.FinishedAtUtc = clock.GetUtcNow();
        store.Add(run);
        audit.Record("payments.reconciled", "ReconciliationRun", run.Id.ToString(), data: new
        {
            run.Trigger, run.PaymentsChecked, run.ProcessorChecked, run.FindingCount, run.ProcessorUnavailable, run.Truncated,
        });
        await store.SaveAsync(cancellationToken);

        if (run.FindingCount > 0)
            logger.LogWarning("Reconciliation found {Findings} problems in {Payments} payments", run.FindingCount, run.PaymentsChecked);
        return await OverviewAsync(cancellationToken);
    }

    public async Task<ReconciliationOverview> GetOverviewAsync(CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
        return await OverviewAsync(cancellationToken);
    }

    /// <summary>The processor's own record of a payment; null when it keeps none, was not used for it, or stopped answering.</summary>
    private async Task<ProcessorChargeState?> AskProcessorAsync(Payment payment, ReconciliationRun run, CancellationToken cancellationToken)
    {
        if (run.ProcessorUnavailable || payment.Processor != processor.Name) return null;
        try
        {
            var state = await processor.GetChargeStateAsync(payment.ProcessorIntentId, cancellationToken);
            if (state is not null) run.ProcessorChecked++;
            return state;
        }
        catch (MarketplaceException failure) when (failure.Code == PaymentErrorCodes.ProcessorUnavailable)
        {
            // Not a finding about this payment: the rest is checked against the ledger only and the run says so.
            run.ProcessorUnavailable = true;
            return null;
        }
    }

    private async Task<ReconciliationOverview> OverviewAsync(CancellationToken cancellationToken)
    {
        var runs = await store.ListRunsAsync(RecentRuns, cancellationToken);
        if (runs.Count == 0) return new ReconciliationOverview(null, [], []);
        var findings = await store.ListFindingsAsync(runs[0].Id, cancellationToken);
        var booked = await bookings.GetAsync([.. findings.Select(f => f.BookingId).Distinct()], cancellationToken);
        return new ReconciliationOverview(ToInfo(runs[0]),
            [.. findings.Select(f => new ReconciliationFindingInfo(f.Id, f.PaymentId, f.BookingId, booked.GetValueOrDefault(f.BookingId)?.Reference ?? "", f.Kind, f.Detail))],
            [.. runs.Select(ToInfo)]);
    }

    private static ReconciliationRunInfo ToInfo(ReconciliationRun r) => new(
        r.Id, r.StartedAtUtc, r.FinishedAtUtc, r.Trigger, r.PaymentsChecked, r.ProcessorChecked, r.ProcessorUnavailable, r.Truncated,
        r.FindingCount, r.ChargedTotal, r.RefundedTotal, r.Currency);
}

/// <summary>Runs reconciliation on a timer while the application is up.</summary>
internal sealed class ReconciliationService(IServiceScopeFactory scopes, IOptions<PaymentsOptions> options, ILogger<ReconciliationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.ReconciliationHours <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(options.Value.ReconciliationHours));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
                    await scope.ServiceProvider.GetRequiredService<IReconciliationManager>().RunAsync(stoppingToken);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    logger.LogWarning("Scheduled reconciliation failed: {Failure}", failure.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
