using Marketplace.Modules.Payments.Configuration;
using Marketplace.Modules.Payments.DataAccess;
using Marketplace.Modules.Payments.Endpoints;
using Marketplace.Modules.Payments.ExternalServices;
using Marketplace.Modules.Payments.Managers;
using Marketplace.SharedKernel;
using Marketplace.Modules.Payments.Seeding;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Seeding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments;

/// <summary>Composition root of the Payments module: payments, the ledger, payout onboarding and processor webhooks.</summary>
public sealed class PaymentsModule : IModule
{
    public string Name => "Payments";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<PaymentsOptions>(PaymentsOptions.Section);
        services.AddSingleton<IValidateOptions<PaymentsOptions>, PaymentsOptionsValidator>();
        // The processor adapter is chosen by Payments:Provider. Only the sandbox exists so far.
        services.AddSingleton<IPaymentProcessor, SandboxPaymentProcessor>();
        services.AddScoped<IPaymentStore, PaymentStore>();
        services.AddScoped<PaymentManager>();
        services.AddScoped<IPaymentManager>(provider => provider.GetRequiredService<PaymentManager>());
        services.AddScoped<IPaymentWebhookHandler>(provider => provider.GetRequiredService<PaymentManager>());
        services.AddScoped<ISandboxPayments>(provider => provider.GetRequiredService<PaymentManager>());
        services.AddScoped<IPayoutManager, PayoutManager>();
        services.AddScoped<ISeedContributor, PaymentsSeeder>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentsModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => PaymentEndpoints.Map(endpoints);
}
