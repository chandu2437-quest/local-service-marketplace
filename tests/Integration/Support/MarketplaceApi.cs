using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Marketplace.Infrastructure.Persistence;
using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.ExternalServices;
using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace Marketplace.IntegrationTests.Support;

/// <summary>
/// One real SQL Server database and one API host shared by all integration tests.
/// Uses a throwaway Testcontainers instance, or the server in MARKETPLACE_TEST_SQL
/// (a connection string without a database) with a uniquely named database.
/// </summary>
public sealed class MarketplaceApi : IAsyncLifetime
{
    public const string TestSqlVariable = "MARKETPLACE_TEST_SQL";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private MsSqlContainer? _container;
    private string? _externalDatabase;
    private string _connectionString = "";
    private WebApplicationFactory<Program> _factory = null!;

    public IServiceProvider Services => _factory.Services;

    public async Task InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable(TestSqlVariable);
        if (string.IsNullOrWhiteSpace(external))
        {
            _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();
            await _container.StartAsync();
            _connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
                { InitialCatalog = "MarketplaceTests" }.ConnectionString;
        }
        else
        {
            _externalDatabase = $"MarketplaceTests_{Guid.NewGuid():N}";
            _connectionString = new SqlConnectionStringBuilder(external) { InitialCatalog = _externalDatabase }.ConnectionString;
        }

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:ConnectionString", _connectionString);
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("Database:SeedDemoData", "true");
            builder.UseSetting("Auth:RequireAdminMfa", "true"); // as in staging and production
            builder.UseSetting("RateLimit:RequestsPerMinute", "100000");
            builder.UseSetting("RateLimit:AuthRequestsPerMinute", "100000");
            // Background work is run by hand in tests (DispatchOutboxAsync, SweepRequestsAsync), so results do not depend on timing.
            builder.UseSetting("Outbox:PollSeconds", "0");
            builder.UseSetting("Outbox:MaxAttempts", "3");
            builder.UseSetting("Requests:SweepSeconds", "0");
            builder.UseSetting("Requests:InitialMatchCount", "3");
            builder.UseSetting("Requests:MaxMatchCount", "5");
            // Reconciliation is started by hand; refunds of 50.00 and more need a second admin.
            builder.UseSetting("Payments:ReconciliationHours", "0");
            builder.UseSetting("Payments:RefundApprovalThreshold", "5000");
        });
        _ = _factory.Server; // start the host: migrates and seeds
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        if (_container is not null) await _container.DisposeAsync();
        if (_externalDatabase is not null)
        {
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(
                new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" }.ConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"ALTER DATABASE [{_externalDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_externalDatabase}];";
            await command.ExecuteNonQueryAsync();
        }
    }

    public HttpClient Anonymous() => _factory.CreateClient();

    /// <summary>Delivers queued outbox events now (notifications and follow-up work). Returns how many were handled.</summary>
    public Task<int> DispatchOutboxAsync() =>
        Services.GetRequiredService<Marketplace.SharedKernel.Messaging.IOutboxDispatcher>().DispatchPendingAsync(CancellationToken.None);

    /// <summary>Runs the request maintenance sweep now, as the background service would.</summary>
    public async Task<int> SweepRequestsAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
        return await scope.ServiceProvider.GetRequiredService<Marketplace.Modules.Requests.Managers.IRequestMaintenance>().SweepAsync(CancellationToken.None);
    }

    /// <summary>Subjects of the emails the sandbox holds for an address, newest first.</summary>
    public async Task<IReadOnlyList<string>> EmailSubjectsAsync(string email) =>
        [.. (await Services.GetRequiredService<Marketplace.Infrastructure.ExternalServices.ISandboxMailbox>().ListAsync(email, 50, CancellationToken.None))
            .Select(message => message.Subject)];

    public async Task<IReadOnlyList<string>> EmailBodiesAsync(string email) =>
        [.. (await Services.GetRequiredService<Marketplace.Infrastructure.ExternalServices.ISandboxMailbox>().ListAsync(email, 50, CancellationToken.None))
            .Select(message => message.TextBody)];

    /// <summary>
    /// A second host on the same database that takes payments through the Stripe adapter,
    /// with <paramref name="stripe"/> answering in Stripe's place. Dispose it after use.
    /// </summary>
    public WebApplicationFactory<Program> WithStripe(FakeStripe stripe) => _factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Payments:Provider", "Stripe");
        builder.UseSetting("Payments:StripeSecretKey", FakeStripe.SecretKey);
        builder.UseSetting("Payments:WebhookSecret", FakeStripe.WebhookSecret);
        builder.UseSetting("Payments:ReturnBaseUrl", FakeStripe.ReturnBaseUrl);
        // The adapter's typed HTTP client is registered under its class name.
        builder.ConfigureTestServices(services =>
            services.AddHttpClient("StripePaymentProcessor").ConfigurePrimaryHttpMessageHandler(() => stripe));
    });

    /// <summary>The same signed-in person, talking to another host.</summary>
    public static HttpClient On(WebApplicationFactory<Program> host, HttpClient signedIn)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;
        return client;
    }

    public const string DemoPassword = "Sample-accounts-only-2026";
    private static readonly HashSet<string> StaffPersonas = ["admin", "support"];
    private readonly Dictionary<string, string> _personaTokens = [];
    private readonly Dictionary<string, string> _authenticatorKeys = [];

    public static string EmailOf(string persona) => $"{persona}@sandbox.example";

    /// <summary>
    /// Signs in a seeded sample user (for example "sparkle-owner") with email and password
    /// through the real sign-in endpoint. Staff personas first enrol an authenticator, as
    /// staff must in production, and then sign in with a code.
    /// </summary>
    public async Task<HttpClient> SignInAsync(string persona)
    {
        if (_personaTokens.TryGetValue(persona, out var cached)) return WithToken(cached);

        var token = await PasswordSignInAsync(EmailOf(persona), DemoPassword);
        if (StaffPersonas.Contains(persona))
        {
            var key = await EnrolAuthenticatorAsync(WithToken(token));
            _authenticatorKeys[persona] = key;
            token = await PasswordSignInAsync(EmailOf(persona), DemoPassword, Totp.Code(key));
        }
        _personaTokens[persona] = token;
        return WithToken(token);
    }

    public string AuthenticatorKeyOf(string persona) => _authenticatorKeys[persona];

    public async Task<string> PasswordSignInAsync(string email, string password, string? code = null)
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/v1/auth/sign-in", new { email, password, twoFactorCode = code });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    /// <summary>The newest 6-digit code the sandbox emailed to an address.</summary>
    public async Task<string> LatestEmailCodeAsync(string email)
    {
        var mailbox = Services.GetRequiredService<Marketplace.Infrastructure.ExternalServices.ISandboxMailbox>();
        var message = (await mailbox.ListAsync(email, 1, CancellationToken.None)).FirstOrDefault()
                      ?? throw new InvalidOperationException($"No email was sent to {email}.");
        return System.Text.RegularExpressions.Regex.Match(message.TextBody, @"\b\d{6}\b").Value;
    }

    public async Task<int> EmailCountAsync(string email) =>
        (await Services.GetRequiredService<Marketplace.Infrastructure.ExternalServices.ISandboxMailbox>().ListAsync(email, 50, CancellationToken.None)).Count;

    /// <summary>Registers an account, confirms its email with the emailed code and signs in.</summary>
    public async Task<HttpClient> RegisterConfirmedAsync(string email, string password, string name = "Pat Person")
    {
        var client = _factory.CreateClient();
        (await client.PostAsJsonAsync("/v1/auth/register", new { email, password, displayName = name })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/v1/auth/email/confirm", new { email, code = await LatestEmailCodeAsync(email) })).EnsureSuccessStatusCode();
        return WithToken(await PasswordSignInAsync(email, password));
    }

    /// <summary>Enrols an authenticator for the signed-in account and returns its shared key.</summary>
    public static async Task<string> EnrolAuthenticatorAsync(HttpClient client)
    {
        var enrollment = await client.PostAsync("/v1/auth/mfa/enrollment", null);
        enrollment.EnsureSuccessStatusCode();
        var key = (await enrollment.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!;
        var completed = await client.PostAsJsonAsync("/v1/auth/mfa/enrollment/complete", new { code = Totp.Code(key) });
        completed.EnsureSuccessStatusCode();
        return key;
    }

    /// <summary>
    /// A client holding a token for an arbitrary identity, signed with the platform key.
    /// Simulates what an external identity provider would assert.
    /// </summary>
    public HttpClient ForIdentity(string subject, string email, string name = "Test User", bool hasMfa = false)
    {
        var issuer = Services.GetRequiredService<ITokenIssuer>();
        return WithToken(issuer.Issue(new ExternalIdentity(subject, email, name, hasMfa)).AccessToken);
    }

    public HttpClient NewUser(out string email)
    {
        var id = Guid.NewGuid().ToString("N");
        email = $"user-{id}@test.example";
        return ForIdentity($"test|{id}", email);
    }

    public HttpClient WithToken(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Runs database work as a given actor, bypassing HTTP, to test enforcement in the context itself.</summary>
    public async Task<T> AsActorAsync<T>(Action<ActorContext> signIn, Func<MarketplaceDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        signIn(scope.ServiceProvider.GetRequiredService<ActorContext>());
        return await work(scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>());
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<MarketplaceApi>
{
    public const string Name = "api";
}

public static class HttpExtensions
{
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(MarketplaceApi.Json);

    public static async Task<JsonElement> GetJsonAsync(this HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return await response.ReadJsonAsync();
    }

    /// <summary>Asserts a ProblemDetails response with the expected status and stable error code.</summary>
    public static async Task<JsonElement> ShouldBeProblemAsync(this HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        var problem = await response.ReadJsonAsync();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem;
    }

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string url, object body) =>
        client.PostAsJsonAsync(url, body, MarketplaceApi.Json);

    public static Task<HttpResponseMessage> PutJsonAsync(this HttpClient client, string url, object body) =>
        client.PutAsJsonAsync(url, body, MarketplaceApi.Json);
}
