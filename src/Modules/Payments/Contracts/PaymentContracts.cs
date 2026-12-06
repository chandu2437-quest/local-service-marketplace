using Marketplace.Modules.Payments.BusinessObjects;

namespace Marketplace.Modules.Payments.Contracts;

/// <param name="OnboardingUrl">Where the owner completes the processor's form; only returned when onboarding was just started and is not finished.</param>
public sealed record PayoutAccountResponse(Guid ProviderId, PayoutStatus Status, string Processor, Uri? OnboardingUrl);

/// <param name="Url">The processor's hosted payment page. Null with the sandbox processor, or when there is nothing left to pay.</param>
public sealed record PaymentPageResponse(string Processor, Uri? Url);

/// <param name="Outcome"><c>succeeded</c> or <c>failed</c>.</param>
public sealed record SimulatePaymentRequest(string? Outcome);

public sealed record WebhookResponse(string Result);
