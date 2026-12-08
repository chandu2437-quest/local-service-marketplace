using System.Net.Mail;
using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.Configuration;
using Marketplace.Modules.Identity.DataAccess;
using Marketplace.Modules.Identity.ExternalServices;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.Messaging;
using Marketplace.SharedKernel.Seeding;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Identity.Managers;

/// <summary>
/// Registration, email confirmation, sign-in and two-step sign-in against the local identity
/// provider. Unavailable (404) when an external provider is configured instead.
/// </summary>
public interface IAccountManager
{
    Task<RegistrationOutcome> RegisterAsync(Registration input, CancellationToken cancellationToken);
    Task ConfirmEmailAsync(string? email, string? code, CancellationToken cancellationToken);
    /// <summary>Always succeeds, so it cannot be used to find out which emails are registered.</summary>
    Task ResendEmailConfirmationAsync(string? email, CancellationToken cancellationToken);
    Task<IssuedToken> SignInAsync(Credentials input, CancellationToken cancellationToken);

    Task<MfaStatus> GetMfaStatusAsync(CancellationToken cancellationToken);
    Task<MfaEnrollment> BeginAuthenticatorEnrollmentAsync(CancellationToken cancellationToken);
    Task BeginEmailEnrollmentAsync(CancellationToken cancellationToken);
    Task<RecoveryCodes> CompleteEnrollmentAsync(string method, string? code, CancellationToken cancellationToken);
    /// <summary>Emails a current code to a signed-in user whose second step is email (to change settings).</summary>
    Task SendEmailSecondStepCodeAsync(CancellationToken cancellationToken);
    Task DisableMfaAsync(string? password, string? code, CancellationToken cancellationToken);

    Task<DemoAccounts> ListDemoAccountsAsync(CancellationToken cancellationToken);
}

internal sealed class AccountManager(
    ILocalIdentityProvider identityProvider, ITokenIssuer tokens, IEmailSender email, IUserStore users, ICurrentActor actor,
    IAuditLog audit, IMarketplaceDb db, IOptions<AuthOptions> options) : IAccountManager
{
    public const string InvalidCredentialsCode = "auth.invalid_credentials";
    public const string MfaRequiredCode = "auth.mfa_required";
    public const string EmailNotConfirmedCode = "auth.email_not_confirmed";
    private const string CodeLifetime = "It works for a few minutes.";

    public async Task<RegistrationOutcome> RegisterAsync(Registration input, CancellationToken cancellationToken)
    {
        EnsureLocalIdentity();
        // Check everything up front so one attempt reports every problem, next to its field.
        var errors = new ValidationErrors();
        if (DisplayNameRules.Problem(input.DisplayName) is { } nameProblem) errors.Add("displayName", nameProblem);

        var address = string.IsNullOrWhiteSpace(input.Email) ? null : ExternalIdentity.NormalizeEmail(input.Email);
        if (address is null) errors.Add("email", "Enter your email address.");
        else if (address.Length > 320 || !IsEmail(address)) errors.Add("email", "Enter a valid email address, for example name@example.com.");
        else if (await identityProvider.EmailExistsAsync(address)) errors.Add("email", LocalIdentityProvider.AlreadyRegistered);

        foreach (var problem in PasswordRules.Problems(input.Password, address, input.DisplayName)) errors.Add("password", problem);
        errors.ThrowIfAny();

        var result = await identityProvider.RegisterAsync(address!, input.Password!, input.DisplayName!.Trim());
        if (!result.Succeeded) throw Errors.Invalid(result.Errors);

        await SendConfirmationAsync(address!, cancellationToken);
        return new RegistrationOutcome(address!, EmailConfirmationRequired: true);
    }

    public async Task ConfirmEmailAsync(string? emailAddress, string? code, CancellationToken cancellationToken)
    {
        EnsureLocalIdentity();
        if (string.IsNullOrWhiteSpace(emailAddress) || string.IsNullOrWhiteSpace(code)
            || !await identityProvider.ConfirmEmailAsync(ExternalIdentity.NormalizeEmail(emailAddress), code))
            throw Errors.Invalid("code", "That code is not correct or has expired. Ask for a new one and try again.");
    }

    public async Task ResendEmailConfirmationAsync(string? emailAddress, CancellationToken cancellationToken)
    {
        EnsureLocalIdentity();
        if (!string.IsNullOrWhiteSpace(emailAddress))
            await SendConfirmationAsync(ExternalIdentity.NormalizeEmail(emailAddress), cancellationToken);
    }

    public async Task<IssuedToken> SignInAsync(Credentials input, CancellationToken cancellationToken)
    {
        EnsureLocalIdentity();
        // Saying a field is empty reveals nothing about accounts, and is more helpful than "incorrect".
        var missing = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(input.Email)) missing.Add("email", "Enter your email address.");
        if (string.IsNullOrEmpty(input.Password)) missing.Add("password", "Enter your password.");
        missing.ThrowIfAny();

        var result = await identityProvider.SignInAsync(ExternalIdentity.NormalizeEmail(input.Email!), input.Password!, input.TwoFactorCode);
        switch (result.Outcome)
        {
            case SignInOutcome.Succeeded:
                return tokens.Issue(result.Identity!);

            case SignInOutcome.EmailNotConfirmed:
                await SendCodeAsync(result.Email!, "Confirm your email", "Your confirmation code is", result.CodeToEmail!, cancellationToken);
                throw new MarketplaceException(401, EmailNotConfirmedCode, "Confirm your email address first. We just sent you a new code.");

            case SignInOutcome.MfaRequired:
                var byEmail = result.MfaMethod == TwoFactorMethods.Email;
                if (byEmail)
                    await SendCodeAsync(result.Email!, "Your sign-in code", "Your sign-in code is", result.CodeToEmail!, cancellationToken);
                throw new MarketplaceException(401, MfaRequiredCode,
                    byEmail ? "Enter the code we emailed you." : "Enter the code from your authenticator app.")
                {
                    Extensions = new Dictionary<string, object?> { ["method"] = result.MfaMethod },
                };

            default:
                throw InvalidCredentials();
        }
    }

    public async Task<MfaStatus> GetMfaStatusAsync(CancellationToken cancellationToken) =>
        await identityProvider.GetMfaStatusAsync(await CurrentAccountIdAsync(cancellationToken)) ?? throw Errors.Unauthenticated();

    public async Task<MfaEnrollment> BeginAuthenticatorEnrollmentAsync(CancellationToken cancellationToken)
    {
        var accountId = await CurrentAccountIdAsync(cancellationToken);
        return await identityProvider.BeginAuthenticatorEnrollmentAsync(accountId) ?? throw AlreadyOn();
    }

    public async Task BeginEmailEnrollmentAsync(CancellationToken cancellationToken)
    {
        var accountId = await CurrentAccountIdAsync(cancellationToken);
        var code = await identityProvider.BeginEmailEnrollmentAsync(accountId) ?? throw AlreadyOn();
        await SendCodeAsync(code.Email, "Turn on two-step sign-in", "Your code to turn on two-step sign-in is", code.Code, cancellationToken);
    }

    public async Task<RecoveryCodes> CompleteEnrollmentAsync(string method, string? code, CancellationToken cancellationToken)
    {
        var accountId = await CurrentAccountIdAsync(cancellationToken);
        if (method is not (TwoFactorMethods.Authenticator or TwoFactorMethods.Email)) throw Errors.Invalid("method", "Unknown method.");
        if (string.IsNullOrWhiteSpace(code)) throw Errors.Invalid("code", "Enter the 6-digit code.");
        if ((await identityProvider.GetMfaStatusAsync(accountId))?.Enabled == true) throw AlreadyOn();

        var recoveryCodes = await identityProvider.CompleteEnrollmentAsync(accountId, method, code)
                            ?? throw Errors.Invalid("code", "That code is not correct or has expired. Try again.");
        audit.Record("account.mfa_enabled", "User", actor.UserId!.Value.ToString(), data: new { method });
        await db.SaveChangesAsync(cancellationToken);
        return new RecoveryCodes(recoveryCodes);
    }

    public async Task SendEmailSecondStepCodeAsync(CancellationToken cancellationToken)
    {
        var accountId = await CurrentAccountIdAsync(cancellationToken);
        var code = await identityProvider.CreateEmailSecondStepCodeAsync(accountId)
                   ?? throw Errors.Conflict("This account does not use emailed codes.");
        await SendCodeAsync(code.Email, "Your security code", "Your security code is", code.Code, cancellationToken);
    }

    public async Task DisableMfaAsync(string? password, string? code, CancellationToken cancellationToken)
    {
        var accountId = await CurrentAccountIdAsync(cancellationToken);
        if ((await identityProvider.GetMfaStatusAsync(accountId))?.Enabled != true)
            throw Errors.Conflict("Two-step sign-in is not turned on for this account.");
        var errors = new ValidationErrors();
        if (string.IsNullOrEmpty(password)) errors.Add("password", "Enter your password.");
        if (string.IsNullOrWhiteSpace(code)) errors.Add("code", "Enter a current code or a recovery code.");
        errors.ThrowIfAny();

        if (!await identityProvider.DisableMfaAsync(accountId, password!, code!))
            throw Errors.Invalid("code", "The password or code is not correct.");
        audit.Record("account.mfa_disabled", "User", actor.UserId!.Value.ToString());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<DemoAccounts> ListDemoAccountsAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.DemoAccountsEnabled) throw Errors.NotFound();
        var people = await users.ListByEmailSuffixAsync(DemoIds.DemoEmailSuffix, cancellationToken);
        return new DemoAccounts(settings.DemoAccountPassword!,
            [.. people.Select(u => new DemoAccount(u.Email, u.DisplayName, u.PlatformRole))]);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private async Task SendConfirmationAsync(string address, CancellationToken cancellationToken)
    {
        if (await identityProvider.CreateEmailConfirmationCodeAsync(address) is { } code)
            await SendCodeAsync(address, "Confirm your email", "Your confirmation code is", code, cancellationToken);
    }

    private Task SendCodeAsync(string to, string subject, string lead, string code, CancellationToken cancellationToken) =>
        email.SendAsync(new EmailMessage(to, $"{subject} - {Brand.Name}",
            $"{lead} {code}\n\n{CodeLifetime} If you did not ask for this, you can ignore this email."), cancellationToken);

    private void EnsureLocalIdentity()
    {
        if (!options.Value.LocalIdentityEnabled) throw Errors.NotFound();
    }

    /// <summary>The local account behind the signed-in user: its id is the token subject.</summary>
    private async Task<Guid> CurrentAccountIdAsync(CancellationToken cancellationToken)
    {
        EnsureLocalIdentity();
        var userId = actor.UserId ?? throw Errors.Unauthenticated();
        var user = await users.FindAsync(userId, cancellationToken) ?? throw Errors.Unauthenticated();
        if (!Guid.TryParse(user.IdentitySubject, out var accountId) || !await identityProvider.ExistsAsync(accountId))
            throw Errors.Conflict("This account is managed by an external identity provider.");
        return accountId;
    }

    private static MarketplaceException AlreadyOn() => Errors.Conflict("Two-step sign-in is already turned on for this account.");

    private static MarketplaceException InvalidCredentials() =>
        new(401, InvalidCredentialsCode, "Email or password is incorrect.");

    private static bool IsEmail(string value) =>
        MailAddress.TryCreate(value.Trim(), out var address) && address.Address == value.Trim() && address.Host.Contains('.');
}
