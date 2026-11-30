using System.Net;
using Marketplace.IntegrationTests.Support;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.Modules.Identity.DataObjects;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.IntegrationTests;

/// <summary>The platform as its own identity provider: ASP.NET Core Identity accounts, passwords, lockout and MFA.</summary>
[Collection(ApiCollection.Name)]
public sealed class LocalIdentityTests(MarketplaceApi api)
{
    private const string Password = "correct horse battery staple";

    private static string NewEmail() => $"person-{Guid.NewGuid():N}@test.example";

    private async Task<(HttpClient Client, string Email)> RegisterAsync(string? email = null, string name = "Pat Person")
    {
        email ??= NewEmail();
        var response = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = Password, displayName = name });
        response.EnsureSuccessStatusCode();
        return (api.WithToken((await response.ReadJsonAsync()).GetProperty("accessToken").GetString()!), email);
    }

    [Fact]
    public async Task Registering_creates_an_account_and_signs_the_person_in_as_a_customer()
    {
        var (client, email) = await RegisterAsync(name: "  Pat Person ");
        var me = await client.GetJsonAsync("/v1/me");
        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.Equal("Pat Person", me.GetProperty("displayName").GetString());
        Assert.Equal("None", me.GetProperty("platformRole").GetString());
        Assert.False(me.GetProperty("hasMfa").GetBoolean());
    }

    [Fact]
    public async Task Password_is_stored_hashed_never_in_clear_text()
    {
        var (_, email) = await RegisterAsync();
        var hash = await api.AsActorAsync(a => a.BecomeSystem(),
            db => db.Set<Account>().Where(a => a.Email == email).Select(a => a.PasswordHash).SingleAsync());
        Assert.False(string.IsNullOrEmpty(hash));
        Assert.DoesNotContain(Password, hash);
    }

    [Fact]
    public async Task Sign_in_works_with_the_right_password_regardless_of_email_case()
    {
        var (_, email) = await RegisterAsync();
        var token = await api.PasswordSignInAsync(email.ToUpperInvariant(), Password);
        Assert.Equal(email, (await api.WithToken(token).GetJsonAsync("/v1/me")).GetProperty("email").GetString());
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_answer()
    {
        var (_, email) = await RegisterAsync();
        var wrongPassword = await api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { email, password = "not the password" });
        var unknownEmail = await api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { email = NewEmail(), password = Password });

        var first = await wrongPassword.ShouldBeProblemAsync(401, "auth.invalid_credentials");
        var second = await unknownEmail.ShouldBeProblemAsync(401, "auth.invalid_credentials");
        Assert.Equal(first.GetProperty("detail").GetString(), second.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Registration_validates_input_and_rejects_weak_passwords_and_duplicates()
    {
        var invalid = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email = "not-an-email", password = "", displayName = "" });
        var errors = (await invalid.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        Assert.True(errors.TryGetProperty("email", out _));
        Assert.True(errors.TryGetProperty("password", out _));
        Assert.True(errors.TryGetProperty("displayName", out _));

        var weak = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email = NewEmail(), password = "short", displayName = "Pat" });
        Assert.True((await weak.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").TryGetProperty("password", out _));

        var (_, email) = await RegisterAsync();
        var duplicate = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = Password, displayName = "Pat" });
        Assert.True((await duplicate.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Account_locks_after_repeated_failures_even_for_the_right_password()
    {
        var (_, email) = await RegisterAsync();
        for (var attempt = 0; attempt < 5; attempt++)
            await (await api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { email, password = "wrong password" }))
                .ShouldBeProblemAsync(401, "auth.invalid_credentials");

        var locked = await api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { email, password = Password });
        await locked.ShouldBeProblemAsync(401, "auth.invalid_credentials");
    }

    [Fact]
    public async Task Authenticator_enrolment_makes_a_code_mandatory_at_sign_in()
    {
        var (client, email) = await RegisterAsync();
        var userId = (await client.GetJsonAsync("/v1/me")).GetProperty("id").GetGuid();

        var enrollment = await (await client.PostAsync("/v1/auth/mfa/enrollment", null)).ReadJsonAsync();
        var key = enrollment.GetProperty("sharedKey").GetString()!;
        Assert.StartsWith("otpauth://totp/", enrollment.GetProperty("authenticatorUri").GetString());

        // Asking again before finishing returns the same key, so a page reload does not break setup.
        var again = await (await client.PostAsync("/v1/auth/mfa/enrollment", null)).ReadJsonAsync();
        Assert.Equal(key, again.GetProperty("sharedKey").GetString());

        var wrong = await client.PostJsonAsync("/v1/auth/mfa/enrollment/complete", new { code = "000000" });
        await wrong.ShouldBeProblemAsync(422, "request.invalid");
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostJsonAsync("/v1/auth/mfa/enrollment/complete", new { code = Totp.Code(key) })).StatusCode);

        // Password alone is no longer enough.
        await (await api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { email, password = Password }))
            .ShouldBeProblemAsync(401, "auth.mfa_required");
        await (await api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { email, password = Password, twoFactorCode = "123456" }))
            .ShouldBeProblemAsync(401, "auth.invalid_credentials");

        var token = await api.PasswordSignInAsync(email, Password, Totp.Code(key));
        Assert.True((await api.WithToken(token).GetJsonAsync("/v1/me")).GetProperty("hasMfa").GetBoolean());

        // Enrolling twice is refused, and the event is audited.
        await (await client.PostAsync("/v1/auth/mfa/enrollment", null)).ShouldBeProblemAsync(409, "resource.conflict");
        var audited = await api.AsActorAsync(a => a.BecomeSystem(),
            db => db.Set<AuditEntry>().AnyAsync(e => e.Action == "account.mfa_enabled" && e.EntityId == userId.ToString()));
        Assert.True(audited);
    }

    [Fact]
    public async Task Administrator_has_no_admin_powers_until_signing_in_with_a_code()
    {
        var withCode = await api.SignInAsync("admin"); // enrols an authenticator, then signs in with a code
        Assert.Equal("Admin", (await withCode.GetJsonAsync("/v1/me")).GetProperty("platformRole").GetString());

        // The same administrator can no longer get a session with the password alone.
        var passwordOnly = await api.Anonymous().PostJsonAsync("/v1/auth/sign-in",
            new { email = MarketplaceApi.EmailOf("admin"), password = MarketplaceApi.DemoPassword });
        await passwordOnly.ShouldBeProblemAsync(401, "auth.mfa_required");
    }

    [Fact]
    public async Task Enrolment_requires_a_signed_in_user()
    {
        await (await api.Anonymous().PostAsync("/v1/auth/mfa/enrollment", null)).ShouldBeProblemAsync(401, "auth.unauthenticated");
    }

    [Fact]
    public async Task Sample_accounts_are_listed_for_local_development()
    {
        var demo = await api.Anonymous().GetJsonAsync("/v1/auth/demo-accounts");
        Assert.Equal(7, demo.GetProperty("accounts").GetArrayLength());
        Assert.Equal(MarketplaceApi.DemoPassword, demo.GetProperty("password").GetString());
    }
}
