using System.Net;
using Marketplace.IntegrationTests.Support;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.Modules.Identity.DataObjects;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.IntegrationTests;

/// <summary>
/// The platform as its own identity provider: ASP.NET Core Identity accounts, email
/// confirmation, passwords, lockout and two-step sign-in.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LocalIdentityTests(MarketplaceApi api)
{
    private const string Password = "correct horse battery staple";

    private static string NewEmail() => $"person-{Guid.NewGuid():N}@test.example";

    private async Task<(HttpClient Client, string Email)> RegisterAsync(string name = "Pat Person")
    {
        var email = NewEmail();
        return (await api.RegisterConfirmedAsync(email, Password, name), email);
    }

    private Task<HttpResponseMessage> SignInAsync(string email, string password = Password, string? code = null) =>
        api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { email, password, twoFactorCode = code });

    // ---- Registration and email confirmation -------------------------------------------------

    [Fact]
    public async Task Registering_requires_confirming_the_email_before_signing_in()
    {
        var email = NewEmail();
        var registered = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = Password, displayName = "  Pat Person " });
        var body = await registered.ReadJsonAsync();
        Assert.Equal(email, body.GetProperty("email").GetString());
        Assert.True(body.GetProperty("emailConfirmationRequired").GetBoolean());
        Assert.False(body.TryGetProperty("accessToken", out _)); // registering does not sign anyone in
        var firstCode = await api.LatestEmailCodeAsync(email);
        Assert.Matches(@"^\d{6}$", firstCode);

        // The right password is not enough yet; the attempt sends a fresh code.
        await (await SignInAsync(email)).ShouldBeProblemAsync(401, "auth.email_not_confirmed");
        Assert.Equal(2, await api.EmailCountAsync(email));

        var wrong = firstCode == "000000" ? "111111" : "000000";
        await (await api.Anonymous().PostJsonAsync("/v1/auth/email/confirm", new { email, code = wrong })).ShouldBeProblemAsync(422, "request.invalid");
        Assert.Equal(HttpStatusCode.NoContent,
            (await api.Anonymous().PostJsonAsync("/v1/auth/email/confirm", new { email, code = await api.LatestEmailCodeAsync(email) })).StatusCode);

        var me = await api.WithToken(await api.PasswordSignInAsync(email, Password)).GetJsonAsync("/v1/me");
        Assert.Equal("Pat Person", me.GetProperty("displayName").GetString());
        Assert.Equal("None", me.GetProperty("platformRole").GetString());

        // A used code cannot confirm again.
        await (await api.Anonymous().PostJsonAsync("/v1/auth/email/confirm", new { email, code = firstCode })).ShouldBeProblemAsync(422, "request.invalid");
    }

    [Fact]
    public async Task Someone_without_the_password_cannot_tell_whether_an_email_is_unconfirmed()
    {
        var email = NewEmail();
        (await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = Password, displayName = "Pat" })).EnsureSuccessStatusCode();
        await (await SignInAsync(email, "not the password")).ShouldBeProblemAsync(401, "auth.invalid_credentials");
    }

    [Fact]
    public async Task Resending_a_confirmation_never_reveals_which_emails_exist()
    {
        var unconfirmed = NewEmail();
        (await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email = unconfirmed, password = Password, displayName = "Pat" })).EnsureSuccessStatusCode();
        var (_, confirmed) = await RegisterAsync();
        var unknown = NewEmail();
        var confirmedBefore = await api.EmailCountAsync(confirmed);

        foreach (var address in new[] { unconfirmed, confirmed, unknown })
            Assert.Equal(HttpStatusCode.NoContent,
                (await api.Anonymous().PostJsonAsync("/v1/auth/email/resend", new { email = address })).StatusCode);

        Assert.Equal(2, await api.EmailCountAsync(unconfirmed));          // a new code
        Assert.Equal(confirmedBefore, await api.EmailCountAsync(confirmed)); // nothing to confirm
        Assert.Equal(0, await api.EmailCountAsync(unknown));              // nobody to email
    }

    [Fact]
    public async Task Confirmation_codes_cannot_be_guessed_by_trying_them_all()
    {
        var email = NewEmail();
        (await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = Password, displayName = "Pat" })).EnsureSuccessStatusCode();
        var real = await api.LatestEmailCodeAsync(email);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var guess = (attempt * 111_111).ToString("D6");
            if (guess == real) guess = "999999";
            await (await api.Anonymous().PostJsonAsync("/v1/auth/email/confirm", new { email, code = guess })).ShouldBeProblemAsync(422, "request.invalid");
        }
        // After five wrong guesses even the right code is refused for a while.
        await (await api.Anonymous().PostJsonAsync("/v1/auth/email/confirm", new { email, code = real })).ShouldBeProblemAsync(422, "request.invalid");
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
        var first = await (await SignInAsync(email, "not the password")).ShouldBeProblemAsync(401, "auth.invalid_credentials");
        var second = await (await SignInAsync(NewEmail())).ShouldBeProblemAsync(401, "auth.invalid_credentials");
        Assert.Equal(first.GetProperty("detail").GetString(), second.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Registration_reports_every_problem_at_once_next_to_its_field()
    {
        var invalid = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email = "not-an-email", password = "short", displayName = "<b>x</b>" });
        var errors = (await invalid.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        Assert.True(errors.TryGetProperty("email", out _));
        Assert.True(errors.TryGetProperty("displayName", out _));
        Assert.Contains("at least 12 characters", errors.GetProperty("password")[0].GetString());

        var empty = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { });
        Assert.Equal(3, (await empty.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").EnumerateObject().Count());
    }

    [Theory]
    [InlineData("password1234")]
    [InlineData("qwertyuiop12")]
    [InlineData("P@ssw0rd123456")]
    public async Task Common_passwords_are_refused(string password)
    {
        var response = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email = NewEmail(), password, displayName = "Pat Person" });
        var errors = (await response.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        Assert.Contains("harder to guess", errors.GetProperty("password")[0].GetString());
    }

    [Fact]
    public async Task Password_must_not_contain_the_email_or_name()
    {
        var email = NewEmail();
        var withEmail = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = email, displayName = "Pat Person" });
        Assert.Contains("name or email", (await withEmail.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").GetProperty("password")[0].GetString());

        var withName = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = "person-kettle-harbour-92", displayName = "Pat Person" });
        Assert.Contains("name or email", (await withName.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").GetProperty("password")[0].GetString());
    }

    [Fact]
    public async Task Registering_an_existing_email_is_refused_with_a_helpful_message()
    {
        var (_, email) = await RegisterAsync();
        var duplicate = await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email = email.ToUpperInvariant(), password = Password, displayName = "Pat" });
        var message = (await duplicate.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").GetProperty("email")[0].GetString();
        Assert.Equal("An account with this email already exists. Sign in instead, or use a different email.", message);
    }

    [Fact]
    public async Task Sign_in_says_which_field_is_empty()
    {
        var errors = (await (await api.Anonymous().PostJsonAsync("/v1/auth/sign-in", new { })).ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        Assert.Equal("Enter your email address.", errors.GetProperty("email")[0].GetString());
        Assert.Equal("Enter your password.", errors.GetProperty("password")[0].GetString());
    }

    [Fact]
    public async Task Account_locks_after_repeated_failures_even_for_the_right_password()
    {
        var (_, email) = await RegisterAsync();
        for (var attempt = 0; attempt < 5; attempt++)
            await (await SignInAsync(email, "wrong password")).ShouldBeProblemAsync(401, "auth.invalid_credentials");
        await (await SignInAsync(email)).ShouldBeProblemAsync(401, "auth.invalid_credentials");
    }

    // ---- Two-step sign-in ----------------------------------------------------------------------

    [Fact]
    public async Task Authenticator_enrolment_makes_a_code_mandatory_and_gives_recovery_codes()
    {
        var (client, email) = await RegisterAsync();
        var userId = (await client.GetJsonAsync("/v1/me")).GetProperty("id").GetGuid();
        Assert.False((await client.GetJsonAsync("/v1/auth/mfa")).GetProperty("enabled").GetBoolean());

        var enrollment = await (await client.PostAsync("/v1/auth/mfa/enrollment", null)).ReadJsonAsync();
        var key = enrollment.GetProperty("sharedKey").GetString()!;
        Assert.StartsWith("otpauth://totp/", enrollment.GetProperty("authenticatorUri").GetString());
        // Asking again before finishing returns the same key, so a page reload does not break setup.
        Assert.Equal(key, (await (await client.PostAsync("/v1/auth/mfa/enrollment", null)).ReadJsonAsync()).GetProperty("sharedKey").GetString());

        await (await client.PostJsonAsync("/v1/auth/mfa/enrollment/complete", new { code = "000000" })).ShouldBeProblemAsync(422, "request.invalid");
        var completed = await (await client.PostJsonAsync("/v1/auth/mfa/enrollment/complete", new { code = Totp.Code(key) })).ReadJsonAsync();
        var recoveryCodes = completed.GetProperty("codes").EnumerateArray().Select(c => c.GetString()!).ToList();
        Assert.Equal(8, recoveryCodes.Distinct().Count());

        var status = await client.GetJsonAsync("/v1/auth/mfa");
        Assert.Equal("authenticator", status.GetProperty("method").GetString());
        Assert.Equal(8, status.GetProperty("recoveryCodesLeft").GetInt32());

        // Password alone is no longer enough.
        var needsCode = await (await SignInAsync(email)).ShouldBeProblemAsync(401, "auth.mfa_required");
        Assert.Equal("authenticator", needsCode.GetProperty("method").GetString());
        await (await SignInAsync(email, code: "123456")).ShouldBeProblemAsync(401, "auth.invalid_credentials");
        var token = await api.PasswordSignInAsync(email, Password, Totp.Code(key));
        Assert.True((await api.WithToken(token).GetJsonAsync("/v1/me")).GetProperty("hasMfa").GetBoolean());

        // A recovery code works once in place of the authenticator.
        var viaRecovery = await api.PasswordSignInAsync(email, Password, recoveryCodes[0]);
        Assert.True((await api.WithToken(viaRecovery).GetJsonAsync("/v1/me")).GetProperty("hasMfa").GetBoolean());
        await (await SignInAsync(email, code: recoveryCodes[0])).ShouldBeProblemAsync(401, "auth.invalid_credentials");
        Assert.Equal(7, (await client.GetJsonAsync("/v1/auth/mfa")).GetProperty("recoveryCodesLeft").GetInt32());

        await (await client.PostAsync("/v1/auth/mfa/enrollment", null)).ShouldBeProblemAsync(409, "resource.conflict");
        var audited = await api.AsActorAsync(a => a.BecomeSystem(),
            db => db.Set<AuditEntry>().AnyAsync(e => e.Action == "account.mfa_enabled" && e.EntityId == userId.ToString()));
        Assert.True(audited);
    }

    [Fact]
    public async Task Two_step_sign_in_by_email_sends_a_code_at_every_sign_in()
    {
        var (client, email) = await RegisterAsync();
        var before = await api.EmailCountAsync(email);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/v1/auth/mfa/email", null)).StatusCode);
        Assert.Equal(before + 1, await api.EmailCountAsync(email));
        var codes = await (await client.PostJsonAsync("/v1/auth/mfa/email/complete", new { code = await api.LatestEmailCodeAsync(email) })).ReadJsonAsync();
        Assert.Equal(8, codes.GetProperty("codes").GetArrayLength());
        Assert.Equal("email", (await client.GetJsonAsync("/v1/auth/mfa")).GetProperty("method").GetString());

        // The password step emails a code and says so.
        var needsCode = await (await SignInAsync(email)).ShouldBeProblemAsync(401, "auth.mfa_required");
        Assert.Equal("email", needsCode.GetProperty("method").GetString());
        Assert.Equal(before + 2, await api.EmailCountAsync(email));

        var token = await api.PasswordSignInAsync(email, Password, await api.LatestEmailCodeAsync(email));
        Assert.True((await api.WithToken(token).GetJsonAsync("/v1/me")).GetProperty("hasMfa").GetBoolean());

        // Turning it off again: ask for a code while signed in, then confirm with password and code.
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/v1/auth/mfa/email/code", null)).StatusCode);
        Assert.Equal(before + 3, await api.EmailCountAsync(email));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostJsonAsync("/v1/auth/mfa/disable",
            new { password = Password, code = await api.LatestEmailCodeAsync(email) })).StatusCode);
        await (await client.PostAsync("/v1/auth/mfa/email/code", null)).ShouldBeProblemAsync(409, "resource.conflict");
    }

    [Fact]
    public async Task Turning_two_step_off_needs_the_password_and_a_code()
    {
        var (client, email) = await RegisterAsync();
        var key = await MarketplaceApi.EnrolAuthenticatorAsync(client);

        var wrongPassword = await client.PostJsonAsync("/v1/auth/mfa/disable", new { password = "not the password", code = Totp.Code(key) });
        await wrongPassword.ShouldBeProblemAsync(422, "request.invalid");
        var wrongCode = await client.PostJsonAsync("/v1/auth/mfa/disable", new { password = Password, code = "000000" });
        await wrongCode.ShouldBeProblemAsync(422, "request.invalid");
        await (await SignInAsync(email)).ShouldBeProblemAsync(401, "auth.mfa_required"); // still on

        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostJsonAsync("/v1/auth/mfa/disable", new { password = Password, code = Totp.Code(key) })).StatusCode);
        Assert.False((await client.GetJsonAsync("/v1/auth/mfa")).GetProperty("enabled").GetBoolean());

        var token = await api.PasswordSignInAsync(email, Password);
        Assert.False((await api.WithToken(token).GetJsonAsync("/v1/me")).GetProperty("hasMfa").GetBoolean());
        await (await client.PostJsonAsync("/v1/auth/mfa/disable", new { password = Password, code = "1" })).ShouldBeProblemAsync(409, "resource.conflict");
    }

    [Fact]
    public async Task Administrator_has_no_admin_powers_until_signing_in_with_a_code()
    {
        var withCode = await api.SignInAsync("admin"); // enrols an authenticator, then signs in with a code
        Assert.Equal("Admin", (await withCode.GetJsonAsync("/v1/me")).GetProperty("platformRole").GetString());

        // The same administrator can no longer get a session with the password alone.
        await (await SignInAsync(MarketplaceApi.EmailOf("admin"), MarketplaceApi.DemoPassword)).ShouldBeProblemAsync(401, "auth.mfa_required");
    }

    [Fact]
    public async Task Two_step_settings_require_a_signed_in_user()
    {
        await (await api.Anonymous().GetAsync("/v1/auth/mfa")).ShouldBeProblemAsync(401, "auth.unauthenticated");
        await (await api.Anonymous().PostAsync("/v1/auth/mfa/enrollment", null)).ShouldBeProblemAsync(401, "auth.unauthenticated");
        await (await api.Anonymous().PostAsync("/v1/auth/mfa/email", null)).ShouldBeProblemAsync(401, "auth.unauthenticated");
    }

    [Fact]
    public async Task Sample_accounts_are_listed_and_can_sign_in_without_confirming()
    {
        var demo = await api.Anonymous().GetJsonAsync("/v1/auth/demo-accounts");
        Assert.Equal(13, demo.GetProperty("accounts").GetArrayLength());
        Assert.Equal(MarketplaceApi.DemoPassword, demo.GetProperty("password").GetString());
        Assert.NotEmpty(await api.PasswordSignInAsync(MarketplaceApi.EmailOf("consumer"), MarketplaceApi.DemoPassword));
    }

    [Fact]
    public async Task Development_mailbox_shows_sandbox_emails()
    {
        var email = NewEmail();
        (await api.Anonymous().PostJsonAsync("/v1/auth/register", new { email, password = Password, displayName = "Pat" })).EnsureSuccessStatusCode();
        var messages = await api.Anonymous().GetJsonAsync($"/v1/dev/mailbox?to={Uri.EscapeDataString(email)}");
        var message = Assert.Single(messages.EnumerateArray());
        Assert.Contains("Confirm your email", message.GetProperty("subject").GetString());
        Assert.Contains(await api.LatestEmailCodeAsync(email), message.GetProperty("textBody").GetString());
    }
}
