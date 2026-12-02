namespace Marketplace.SharedKernel.ModuleContracts;

/// <summary>What the owner of a booking decides when its payment succeeds.</summary>
public enum PaymentAcceptance
{
    /// <summary>The booking is confirmed.</summary>
    Accepted = 0,
    /// <summary>The booking can no longer be honoured (its time was given away), so the money must go back.</summary>
    RefundRequired = 1,
}

/// <summary>
/// Implemented by the Bookings module; called by Payments when the processor reports an
/// outcome. Runs inside the payment's unit of work, so both change together or not at all.
/// </summary>
public interface IPaymentOutcomeHandler
{
    Task<PaymentAcceptance> PaymentSucceededAsync(Guid bookingId, CancellationToken cancellationToken);
    Task PaymentFailedAsync(Guid bookingId, CancellationToken cancellationToken);
}
