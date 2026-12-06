using Marketplace.Modules.Requests.BusinessObjects;
using Marketplace.Modules.Requests.Configuration;
using Marketplace.Modules.Requests.DataAccess;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Messaging;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Requests.Managers;

/// <summary>
/// When the booking made from an accepted offer is confirmed, the request is done: it
/// becomes Booked and the competing offers are closed.
/// </summary>
internal sealed class BookedRequestHandler(IRequestStore store, IOutbox outbox, TimeProvider clock) : IOutboxHandler
{
    private const string BookingConfirmed = "booking.confirmed";

    public bool Handles(string type) => type == BookingConfirmed;

    public async Task HandleAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        if (outboxEvent.Guid("quoteId") is not { } quoteId) return;
        if (await store.FindOfferByQuoteAsync(quoteId, cancellationToken) is not { } found) return; // an ordinary booking
        if (await store.FindAsync(found.RequestId, cancellationToken) is not { } aggregate) return;
        var (request, offers, _) = aggregate;
        // Seen before, or the request ended another way meanwhile: nothing to do.
        if (request.Status is RequestStatus.Booked or RequestStatus.Withdrawn) return;
        // Another offer was accepted after this one was released; that choice stands.
        if (request.Status == RequestStatus.Accepted && request.AcceptedOfferId != found.Id) return;

        var now = clock.GetUtcNow();
        var booked = offers.First(o => o.Id == found.Id);
        (booked.Status, booked.UpdatedAtUtc) = (OfferStatus.Accepted, now);
        var closed = offers.Where(o => o.Id != booked.Id && o.Status == OfferStatus.Sent).ToList();
        foreach (var offer in closed) (offer.Status, offer.UpdatedAtUtc) = (OfferStatus.Closed, now);
        (request.Status, request.AcceptedOfferId, request.UpdatedAtUtc) = (RequestStatus.Booked, booked.Id, now);
        if (closed.Count > 0)
            outbox.Enqueue(RequestEvents.OffersClosed, new
            {
                requestId = request.Id, reference = RequestRules.Reference(request.Id), categoryName = request.CategoryName, reason = "booked",
                providerIds = closed.Select(o => o.ProviderId).Distinct().ToArray(),
            });
        // Saved by the dispatcher together with the event being marked handled.
    }
}

/// <summary>A price agreed in an offer can be booked only while that offer is the accepted one.</summary>
internal sealed class OfferQuoteGuard(IRequestStore store, TimeProvider clock) : IQuoteUseGuard
{
    public async Task<string?> WhyUnusableAsync(Guid quoteId, Guid sourceOfferId, CancellationToken cancellationToken)
    {
        var offer = await store.FindOfferAsync(sourceOfferId, cancellationToken);
        if (offer is null || offer.QuoteId != quoteId) return "This offer is no longer available.";
        if (offer.Status != OfferStatus.Accepted) return "This is no longer the offer you accepted. Open your request to choose an offer.";
        if (offer.ValidUntilUtc <= clock.GetUtcNow()) return "This offer has run out. Open your request to see your other offers.";
        return null;
    }
}

/// <summary>Runs the maintenance sweep on a timer while the application is up.</summary>
internal sealed class RequestSweepService(IServiceScopeFactory scopes, IOptions<RequestsOptions> options, ILogger<RequestSweepService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.SweepSeconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.SweepSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
                    await scope.ServiceProvider.GetRequiredService<IRequestMaintenance>().SweepAsync(stoppingToken);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    logger.LogWarning("Request sweep failed: {Failure}", failure.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
