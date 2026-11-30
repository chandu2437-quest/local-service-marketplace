using System.Net.Mail;
using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.Configuration;
using Marketplace.Modules.Identity.DataAccess;
using Marketplace.Modules.Identity.ExternalServices;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.Seeding;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Identity.Managers;

/// <summary>
/// Registration, sign-in and MFA enrolment against the local identity provider.
/// Unavailable (404) when an external provider is configured instead.
/// </summary>
public interface IAccountManager
{
    Task<IssuedToken> RegisterAsync(Registration input, CancellationToken cancellationToken);
    Task<IssuedToken> SignInAsync(Credentials input, CancellationToken cancellationToken);
    Task<MfaEnrollment> BeginMfaEnrollmentAsync(CancellationToken cancellationToken);
    Task CompleteMfaEnrollmentAsync(string? code, CancellationToken cancellationToken);
    Task<DemoAccounts> ListDemoAccountsAsync(CancellationToken cancellationToken);
}

internal sealed class AccountManager(
    ILocalIdentityProvider identityProvider, ITokenIssuer tokens, IUserStore users, ICurrentActor actor,
    IAuditLog audit, IMarketplaceDb db, IOptions<AuthOptions> options) : IAccountManager
{
    public const string InvalidCredentialsCode = "auth.invalid_credentials";
    public const string MfaRequiredCode = "auth.mfa_required";

    public async Task<IssuedToken> RegisterAsync(Registration input, CancellationToken cancellationToken)
    {
        EnsureLocalIdentity();
        var errors = new ValidationErrors()
            .Required("displayName", input.DisplayName, 200)
            .Required("email", input.Email, 320);
        if (string.IsNullOrEmpty(input.Password)) errors.Add("password", "Required.");
        else if (input.Password.Length > 128) errors.Add("password", "Must be 128 characters or fewer.");
        if (!string.IsNullOrWhiteSpace(input.Email) && !IsEmail(input.Email)) errors.Add("email", "Enter a valid email address.");
        errors.ThrowIfAny();

        var email = ExternalIdentity.NormalizeEmail(input.Email!);
        var result = await identityProvider.RegisterAsync(email, input.Password!, input.DisplayName!.Trim());
        if (!result.Succeeded) throw Errors.Invalid(result.Errors);
        return tokens.Issue(result.Identity!);
    }

    public async Task<IssuedToken> SignInAsync(Credentials input, CancellationToken cancellationToken)
    {
        EnsureLocalIdentity();
        if (string.IsNullOrWhiteSpace(input.Email) || string.IsNullOrEmpty(input.Password)) throw InvalidCredentials();

        var result = await identityProvider.SignInAsync(ExternalIdentity.NormalizeEmail(input.Email), input.Password, input.TwoFactorCode);
        return result.Outcome switch
        {
            SignInOutcome.Succeeded => tokens.Issue(result.Identity!),
            SignInOutcome.MfaRequired => throw new MarketplaceException(401, MfaRequiredCode, "Enter the code from your authenticator app."),
            _ => throw InvalidCredentials(),
        };
    }

    public async Task<MfaEnrollment> BeginMfaEnrollmentAsync(CancellationToken cancellationToken)
    {
        var accountId = await CurrentAccountIdAsync(cancellationToken);
        return await identityProvider.BeginMfaEnrollmentAsync(accountId)
               ?? throw Errors.Conflict("Two-step sign-in is already turned on for this account.");
    }

    public async Task CompleteMfaEnrollmentAsync(string? code, CancellationToken cancellationToken)
    {
        var accountId = await CurrentAccountIdAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(code)) throw Errors.Invalid("code", "Enter the 6-digit code from your authenticator app.");
        if (!await identityProvider.CompleteMfaEnrollmentAsync(accountId, code))
            throw Errors.Invalid("code", "That code is not correct. Check your authenticator app and try again.");

        audit.Record("account.mfa_enabled", "User", actor.UserId!.Value.ToString());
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

    private static MarketplaceException InvalidCredentials() =>
        new(401, InvalidCredentialsCode, "Email or password is incorrect.");

    private static bool IsEmail(string value) =>
        MailAddress.TryCreate(value.Trim(), out var address) && address.Address == value.Trim() && address.Host.Contains('.');
}
