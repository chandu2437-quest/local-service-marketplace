namespace Marketplace.SharedKernel.Messaging;

/// <summary>An outbox event that failed too often and was set aside. Only the kind of failure is kept.</summary>
public sealed record DeadLetter(Guid Id, string Type, DateTimeOffset OccurredAtUtc, DateTimeOffset SetAsideAtUtc, int Attempts, string? LastError);

/// <summary>Lets operations see and retry the events the dispatcher gave up on. The caller decides who may.</summary>
public interface IOutboxMonitor
{
    Task<IReadOnlyList<DeadLetter>> ListDeadLettersAsync(int limit, CancellationToken cancellationToken);
    /// <summary>
    /// Puts a set-aside event back in the queue with a fresh count of attempts and saves the
    /// current unit of work. False (and nothing saved) when the event is not set aside.
    /// </summary>
    Task<bool> RetryAsync(Guid eventId, CancellationToken cancellationToken);
}
