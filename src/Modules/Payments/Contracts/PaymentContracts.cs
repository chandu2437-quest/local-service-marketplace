using Marketplace.Modules.Payments.BusinessObjects;

namespace Marketplace.Modules.Payments.Contracts;

public sealed record PayoutAccountResponse(Guid ProviderId, PayoutStatus Status, string Processor);

/// <param name="Outcome"><c>succeeded</c> or <c>failed</c>.</param>
public sealed record SimulatePaymentRequest(string? Outcome);

public sealed record WebhookResponse(string Result);
