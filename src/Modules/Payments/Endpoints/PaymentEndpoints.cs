using Marketplace.Modules.Payments.Configuration;
using Marketplace.Modules.Payments.Contracts;
using Marketplace.Modules.Payments.ExternalServices;
using Marketplace.Modules.Payments.Managers;
using Marketplace.SharedKernel.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.Endpoints;

internal static class PaymentEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // The processor calls this. It is public; the signature is the authentication.
        endpoints.MapPost("/webhooks/payments", async Task<Ok<WebhookResponse>> (HttpRequest request, IPaymentWebhookHandler handler, IPaymentProcessor processor, CancellationToken ct) =>
            {
                using var reader = new StreamReader(request.Body);
                var payload = await reader.ReadToEndAsync(ct);
                var outcome = await handler.HandleAsync(payload, request.Headers[processor.SignatureHeader].FirstOrDefault(), ct);
                return TypedResults.Ok(new WebhookResponse(outcome.ToString()));
            })
            .WithName("PaymentWebhook").WithTags("Payments")
            .WithSummary("Processor events, signed in the processor's signature header (X-Payment-Signature for the sandbox, Stripe-Signature for Stripe). Each event is applied once.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        endpoints.MapGet("/payments/bookings/{bookingId:guid}/page", async Task<Ok<PaymentPageResponse>> (Guid bookingId, IPaymentManager manager, CancellationToken ct) =>
            {
                var page = await manager.GetPaymentPageAsync(bookingId, ct);
                return TypedResults.Ok(new PaymentPageResponse(page.Processor, page.Url));
            })
            .WithName("GetPaymentPage").WithTags("Payments").RequireAuthorization()
            .WithSummary("Where the consumer pays for a booking: the processor's hosted page, or none with the sandbox processor.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status502BadGateway);

        var payouts = endpoints.MapGroup("/provider/organizations/{providerId:guid}/payouts").WithTags("Provider portal").RequireAuthorization();

        payouts.MapGet("", async Task<Ok<PayoutAccountResponse>> (Guid providerId, IPayoutManager manager, CancellationToken ct) =>
            {
                var account = await manager.GetAsync(providerId, ct);
                return TypedResults.Ok(new PayoutAccountResponse(account.ProviderId, account.Status, account.Processor, account.OnboardingUrl));
            })
            .WithName("GetPayoutAccount").ProducesProblem(StatusCodes.Status403Forbidden);

        payouts.MapPost("/onboarding", async Task<Ok<PayoutAccountResponse>> (Guid providerId, IPayoutManager manager, CancellationToken ct) =>
            {
                var account = await manager.StartOnboardingAsync(providerId, ct);
                return TypedResults.Ok(new PayoutAccountResponse(account.ProviderId, account.Status, account.Processor, account.OnboardingUrl));
            })
            .WithName("StartPayoutOnboarding").ProducesProblem(StatusCodes.Status403Forbidden);

        // Stands in for the processor's payment page. Exists only while the sandbox adapter is configured.
        if (endpoints.ServiceProvider.GetRequiredService<IOptions<PaymentsOptions>>().Value.Provider != PaymentsOptions.SandboxProvider) return;

        endpoints.MapPost("/payments/sandbox/bookings/{bookingId:guid}/simulate", async Task<Ok<WebhookResponse>> (
                Guid bookingId, SimulatePaymentRequest request, ISandboxPayments sandbox, CancellationToken ct) =>
            {
                var succeed = request.Outcome switch
                {
                    "succeeded" => true,
                    "failed" => false,
                    _ => throw Errors.Invalid("outcome", "Must be 'succeeded' or 'failed'."),
                };
                return TypedResults.Ok(new WebhookResponse((await sandbox.SimulateAsync(bookingId, succeed, ct)).ToString()));
            })
            .WithName("SimulateSandboxPayment").WithTags("Payments").RequireAuthorization()
            .WithSummary("Sandbox only: plays the processor's part by delivering a signed outcome for a booking's payment.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
