namespace Marketplace.SharedKernel.ModuleContracts;

/// <summary>
/// Implemented by the module an agreed price came from (Requests, for accepted offers);
/// asked by Bookings before a quote is turned into a hold or a booking. A quote row never
/// changes, so whether an agreed price still stands is decided by its source.
/// </summary>
public interface IQuoteUseGuard
{
    /// <summary>Null when the quote may be booked; otherwise the reason to show the consumer.</summary>
    Task<string?> WhyUnusableAsync(Guid quoteId, Guid sourceOfferId, CancellationToken cancellationToken);
}
