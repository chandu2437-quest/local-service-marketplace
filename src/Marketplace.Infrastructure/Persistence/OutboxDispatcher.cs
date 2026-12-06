using System.Text.Json;
using Marketplace.Infrastructure.Configuration;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Marketplace.Infrastructure.Persistence;

/// <summary>
/// Delivers outbox events to the handlers modules registered. Each event gets its own unit
/// of work, running as the system actor: what the handlers change is saved together with
/// the event being marked handled. A failure is retried later with a growing wait and, after
/// the configured number of attempts, set aside (dead-lettered) so it cannot block the rest.
/// One instance of the application runs, so events are not claimed against other dispatchers.
/// </summary>
internal sealed class OutboxDispatcher(
    IServiceScopeFactory scopes, IOptions<OutboxOptions> options, TimeProvider clock, ILogger<OutboxDispatcher> logger) : IOutboxDispatcher
{
    private readonly SemaphoreSlim _oneRunAtATime = new(1, 1);

    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        await _oneRunAtATime.WaitAsync(cancellationToken);
        try
        {
            var handled = 0;
            foreach (var id in await DueAsync(cancellationToken))
                if (await DeliverAsync(id, cancellationToken)) handled++;
            return handled;
        }
        finally
        {
            _oneRunAtATime.Release();
        }
    }

    private async Task<List<Guid>> DueAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>().Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.ProcessedAtUtc == null && m.DeadLetteredAtUtc == null && (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= now))
            .OrderBy(m => m.OccurredAtUtc).Select(m => m.Id).Take(options.Value.BatchSize).ToListAsync(cancellationToken);
    }

    private async Task<bool> DeliverAsync(Guid id, CancellationToken cancellationToken)
    {
        string type = "";
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
            var db = scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>();
            var message = await db.Set<OutboxMessage>().FirstOrDefaultAsync(m => m.Id == id && m.ProcessedAtUtc == null, cancellationToken);
            if (message is null) return false;
            type = message.Type;

            using var payload = JsonDocument.Parse(message.PayloadJson);
            var outboxEvent = new OutboxEvent(message.Id, message.Type, payload.RootElement, message.OccurredAtUtc);
            foreach (var handler in scope.ServiceProvider.GetServices<IOutboxHandler>())
                if (handler.Handles(message.Type)) await handler.HandleAsync(outboxEvent, cancellationToken);

            message.ProcessedAtUtc = clock.GetUtcNow();
            message.Attempts++;
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            await RecordFailureAsync(id, type, failure, cancellationToken);
            return false;
        }
    }

    private async Task RecordFailureAsync(Guid id, string type, Exception failure, CancellationToken cancellationToken)
    {
        // Only the kind of failure is kept and logged: messages can repeat personal data.
        var kind = failure.GetType().Name;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
            var db = scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>();
            var message = await db.Set<OutboxMessage>().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
            if (message is null) return;
            var now = clock.GetUtcNow();
            message.Attempts++;
            message.LastError = kind;
            if (message.Attempts >= options.Value.MaxAttempts)
            {
                message.DeadLetteredAtUtc = now;
                logger.LogError("Outbox event {EventId} ({Type}) set aside after {Attempts} attempts: {Failure}", id, type, message.Attempts, kind);
            }
            else
            {
                message.NextAttemptAtUtc = now.AddSeconds(options.Value.RetryBaseSeconds * Math.Pow(2, message.Attempts - 1));
                logger.LogWarning("Outbox event {EventId} ({Type}) failed on attempt {Attempts}: {Failure}", id, type, message.Attempts, kind);
            }
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception secondFailure) when (secondFailure is not OperationCanceledException)
        {
            logger.LogError("Outbox event {EventId} failed and the failure could not be recorded: {Failure}", id, secondFailure.GetType().Name);
        }
    }
}

/// <summary>Runs the dispatcher on a timer while the application is up.</summary>
internal sealed class OutboxDispatcherService(IOutboxDispatcher dispatcher, IOptions<OutboxOptions> options, ILogger<OutboxDispatcherService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.PollSeconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await dispatcher.DispatchPendingAsync(stoppingToken);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    // For example the database is briefly away; the next tick tries again.
                    logger.LogWarning("Outbox delivery run failed: {Failure}", failure.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
