using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace Marketplace.IntegrationTests;

/// <summary>Configuration is enforced when the host starts. No database is needed here.</summary>
public sealed class HostStartupTests
{
    private static readonly (string Key, string Value) ConnectionString = ("Database:ConnectionString", "Server=unused;Database=unused");
    private static readonly (string Key, string Value) SigningKey = ("Auth:SigningKey", new string('k', 40));

    /// <summary>A host given the booking and payment secrets every deployment supplies, plus the given settings.</summary>
    private static WebApplicationFactory<Program> Factory(string environment, params (string Key, string Value)[] settings) =>
        BareFactory(environment,
        [
            ("Payments:WebhookSecret", new string('w', 40)),
            ("Bookings:AddressEncryptionKey", Convert.ToBase64String(new byte[32])),
            .. settings,
        ]);

    private static WebApplicationFactory<Program> BareFactory(string environment, params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("Database:MigrateOnStartup", "false");
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
        });

    private static string StartupFailures(WebApplicationFactory<Program> factory)
    {
        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        var failures = (error as AggregateException)?.InnerExceptions.ToList() ?? [error];
        Assert.All(failures, failure => Assert.IsType<OptionsValidationException>(failure));
        return string.Join(" | ", failures.Select(failure => failure.Message));
    }

    [Fact]
    public async Task Host_starts_and_reports_live_in_development()
    {
        await using var factory = Factory("Development");
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public void Host_refuses_to_start_when_deploy_supplied_settings_are_missing()
    {
        using var factory = BareFactory("Production");
        var failures = StartupFailures(factory);
        Assert.Contains("ConnectionString", failures);
        Assert.Contains("SigningKey", failures);
        Assert.Contains("WebhookSecret", failures);
        Assert.Contains("AddressEncryptionKey", failures);
    }

    [Fact]
    public void Production_refuses_the_sandbox_email_adapter()
    {
        // Until a real email provider is configured, a production host must not start:
        // confirmation and sign-in codes would never be delivered.
        using var factory = Factory("Production", ConnectionString, SigningKey);
        Assert.Contains("Email:Provider", StartupFailures(factory));
    }

    [Fact]
    public void Azure_email_provider_requires_its_connection_string()
    {
        using var factory = Factory("Staging", ConnectionString, SigningKey, ("Email:Provider", "AzureCommunicationServices"));
        Assert.Contains("Email:ConnectionString", StartupFailures(factory));
    }

    private static readonly (string Key, string Value)[] RealEmail =
    [
        ("Email:Provider", "AzureCommunicationServices"),
        ("Email:ConnectionString", "endpoint=https://unused.communication.azure.test/;accesskey=dW51c2Vk"),
    ];

    private static (string Key, string Value)[] Stripe(string secretKey, string webhookSecret = "whsec_startup_tests_only_00000000000000000000") =>
    [
        ("Payments:Provider", "Stripe"), ("Payments:StripeSecretKey", secretKey), ("Payments:WebhookSecret", webhookSecret),
        ("Payments:ReturnBaseUrl", "https://marketplace.example"),
    ];

    [Fact]
    public void Production_accepts_a_real_email_provider_but_refuses_sandbox_payments()
    {
        using var factory = Factory("Production", [ConnectionString, SigningKey, .. RealEmail]);
        var failures = StartupFailures(factory);
        Assert.DoesNotContain("Email:", failures);
        Assert.Contains("Payments:Provider", failures);
    }

    [Fact]
    public async Task Production_starts_with_real_email_and_live_stripe_keys()
    {
        await using var factory = Factory("Production", [ConnectionString, SigningKey, .. RealEmail, .. Stripe("sk_live_startup_tests_only")]);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public void Stripe_keys_must_match_the_environment_so_real_money_moves_only_in_production()
    {
        using var testInProduction = Factory("Production", [ConnectionString, SigningKey, .. RealEmail, .. Stripe("sk_test_startup_tests_only")]);
        Assert.Contains("test-mode key", StartupFailures(testInProduction));

        using var liveInStaging = Factory("Staging", [ConnectionString, SigningKey, .. Stripe("rk_live_startup_tests_only")]);
        Assert.Contains("live key", StartupFailures(liveInStaging));
    }

    [Fact]
    public async Task Stripe_needs_its_key_its_webhook_secret_and_a_return_address()
    {
        using var incomplete = Factory("Staging", ConnectionString, SigningKey, ("Payments:Provider", "Stripe"));
        var failures = StartupFailures(incomplete);
        Assert.Contains("Payments:StripeSecretKey", failures);
        Assert.Contains("whsec_", failures);
        Assert.Contains("Payments:ReturnBaseUrl", failures);

        await using var complete = Factory("Staging", [ConnectionString, SigningKey, .. Stripe("sk_test_startup_tests_only")]);
        var client = complete.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        // The sandbox's stand-in payment endpoint is not mapped when a real processor is configured.
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsync($"/v1/payments/sandbox/bookings/{Guid.NewGuid()}/simulate", null)).StatusCode);
    }

    [Fact]
    public void Booking_secrets_must_be_well_formed()
    {
        using var factory = Factory("Staging", ConnectionString, SigningKey,
            ("Bookings:AddressEncryptionKey", "not-a-key"), ("Payments:WebhookSecret", "short"));
        var failures = StartupFailures(factory);
        Assert.Contains("AddressEncryptionKey", failures);
        Assert.Contains("WebhookSecret", failures);
    }

    [Fact]
    public async Task Host_starts_outside_development_once_deploy_settings_are_supplied()
    {
        await using var factory = Factory("Staging", ConnectionString, SigningKey);
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        // Sample accounts and the sandbox mailbox do not exist outside Development.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/v1/auth/demo-accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/v1/dev/mailbox?to=a@b.example")).StatusCode);
    }

    [Fact]
    public void Sample_accounts_cannot_be_enabled_outside_development()
    {
        using var factory = Factory("Staging", ConnectionString, SigningKey, ("Auth:DemoAccountPassword", "Sample-accounts-only-2026"));
        Assert.Contains("DemoAccountPassword", StartupFailures(factory));
    }

    [Fact]
    public void Demo_data_cannot_be_seeded_in_production()
    {
        using var factory = Factory("Production", ConnectionString, SigningKey, ("Database:SeedDemoData", "true"));
        Assert.Contains("SeedDemoData", StartupFailures(factory));
    }

    [Fact]
    public void External_identity_provider_requires_its_authority()
    {
        using var factory = Factory("Staging", ConnectionString, ("Auth:LocalIdentityEnabled", "false"));
        Assert.Contains("Authority", StartupFailures(factory));
    }

    [Fact]
    public async Task Switching_to_an_external_identity_provider_is_configuration_only()
    {
        // For example Okta: no signing key, no local sign-in endpoints; tokens are validated against the authority.
        await using var factory = Factory("Staging", ConnectionString,
            ("Auth:LocalIdentityEnabled", "false"), ("Auth:Authority", "https://example.okta.test/oauth2/default"));
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/v1/auth/sign-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/v1/auth/register", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/v1/me")).StatusCode);
    }
}
