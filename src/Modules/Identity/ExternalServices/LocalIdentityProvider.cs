using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.SharedKernel;
using Microsoft.AspNetCore.Identity;

namespace Marketplace.Modules.Identity.ExternalServices;

public enum SignInOutcome
{
    Succeeded,
    /// <summary>Unknown email, wrong password, wrong code or locked out. Deliberately not distinguished.</summary>
    InvalidCredentials,
    /// <summary>Password was correct, but the email address has not been confirmed yet.</summary>
    EmailNotConfirmed,
    /// <summary>Password was correct; a second-step code is needed.</summary>
    MfaRequired,
}

/// <param name="MfaMethod">Set with MfaRequired: how the code reaches the person.</param>
/// <param name="CodeToEmail">Set when a code must now be emailed to <paramref name="Email"/>.</param>
public sealed record SignInResult(
    SignInOutcome Outcome, ExternalIdentity? Identity = null, string? MfaMethod = null, string? Email = null, string? CodeToEmail = null);

public sealed record RegistrationResult(ExternalIdentity? Identity, IReadOnlyDictionary<string, string[]> Errors)
{
    public bool Succeeded => Identity is not null;
}

public sealed record EmailCode(string Email, string Code);

/// <summary>
/// The platform's own identity provider, backed by ASP.NET Core Identity: password hashing,
/// lockout, email confirmation and two-step sign-in (authenticator app or emailed code, with
/// recovery codes). It never sends email itself; it hands codes back to the manager.
/// An external provider (for example Okta) replaces this adapter.
/// </summary>
public interface ILocalIdentityProvider
{
    Task<RegistrationResult> RegisterAsync(string email, string password, string displayName, Guid? accountId = null, bool emailConfirmed = false);
    /// <summary>A fresh confirmation code, or null when there is nothing to confirm.</summary>
    Task<string?> CreateEmailConfirmationCodeAsync(string email);
    Task<bool> ConfirmEmailAsync(string email, string code);
    Task<SignInResult> SignInAsync(string email, string password, string? secondStepCode);
    Task<bool> ExistsAsync(Guid accountId);
    Task<bool> EmailExistsAsync(string email);

    Task<MfaStatus?> GetMfaStatusAsync(Guid accountId);
    /// <summary>Returns null when the account does not exist or already has two-step sign-in on.</summary>
    Task<MfaEnrollment?> BeginAuthenticatorEnrollmentAsync(Guid accountId);
    Task<EmailCode?> BeginEmailEnrollmentAsync(Guid accountId);
    /// <summary>Turns two-step sign-in on with the given method. Returns recovery codes, or null when the code is wrong.</summary>
    Task<IReadOnlyList<string>?> CompleteEnrollmentAsync(Guid accountId, string method, string code);
    /// <summary>A fresh emailed second-step code for an account whose method is email; null otherwise.</summary>
    Task<EmailCode?> CreateEmailSecondStepCodeAsync(Guid accountId);
    Task<bool> DisableMfaAsync(Guid accountId, string password, string code);
}

internal sealed class LocalIdentityProvider(UserManager<Account> accounts) : ILocalIdentityProvider
{
    public const string AuthenticatorIssuer = Brand.Name;
    public const int RecoveryCodeCount = 8;
    public const string AlreadyRegistered = "An account with this email already exists. Sign in instead, or use a different email.";
    private static readonly string AuthenticatorProvider = TokenOptions.DefaultAuthenticatorProvider;
    private static readonly string EmailProvider = TokenOptions.DefaultEmailProvider;

    public async Task<RegistrationResult> RegisterAsync(string email, string password, string displayName, Guid? accountId = null, bool emailConfirmed = false)
    {
        var account = new Account
        {
            Id = accountId ?? Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = displayName,
            EmailConfirmed = emailConfirmed,
        };
        var result = await accounts.CreateAsync(account, password);
        if (result.Succeeded) return new RegistrationResult(ToIdentity(account, hasMfa: false), new Dictionary<string, string[]>());

        var errors = result.Errors
            .Where(e => e.Code != nameof(IdentityErrorDescriber.DuplicateUserName)) // same message as DuplicateEmail
            .GroupBy(e => e.Code.StartsWith("Password", StringComparison.Ordinal) ? "password" : "email")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
        if (errors.Count == 0 || errors.ContainsKey("email")) errors["email"] = [AlreadyRegistered];
        return new RegistrationResult(null, errors);
    }

    public async Task<string?> CreateEmailConfirmationCodeAsync(string email)
    {
        var account = await accounts.FindByEmailAsync(email);
        if (account is null || account.EmailConfirmed) return null;
        return await accounts.GenerateEmailConfirmationTokenAsync(account);
    }

    public async Task<bool> ConfirmEmailAsync(string email, string code)
    {
        var account = await accounts.FindByEmailAsync(email);
        if (account is null || account.EmailConfirmed || await accounts.IsLockedOutAsync(account)) return false;
        if ((await accounts.ConfirmEmailAsync(account, Digits(code))).Succeeded) return true;
        await accounts.AccessFailedAsync(account); // a 6-digit code must not be guessable by trying them all
        return false;
    }

    public async Task<SignInResult> SignInAsync(string email, string password, string? secondStepCode)
    {
        var account = await accounts.FindByEmailAsync(email);
        if (account is null)
        {
            // Spend the same effort as a real check so response time does not reveal which emails exist.
            accounts.PasswordHasher.HashPassword(new Account(), password);
            return new SignInResult(SignInOutcome.InvalidCredentials);
        }
        if (await accounts.IsLockedOutAsync(account)) return new SignInResult(SignInOutcome.InvalidCredentials);

        if (!await accounts.CheckPasswordAsync(account, password))
        {
            await accounts.AccessFailedAsync(account);
            return new SignInResult(SignInOutcome.InvalidCredentials);
        }

        // Only someone who knows the password learns that the email is unconfirmed.
        if (!account.EmailConfirmed)
            return new SignInResult(SignInOutcome.EmailNotConfirmed, Email: account.Email,
                CodeToEmail: await accounts.GenerateEmailConfirmationTokenAsync(account));

        if (account.TwoFactorEnabled)
        {
            var method = account.TwoFactorMethod ?? TwoFactorMethods.Authenticator;
            if (string.IsNullOrWhiteSpace(secondStepCode))
                return new SignInResult(SignInOutcome.MfaRequired, MfaMethod: method, Email: account.Email,
                    CodeToEmail: method == TwoFactorMethods.Email ? await accounts.GenerateTwoFactorTokenAsync(account, EmailProvider) : null);

            if (!await VerifySecondStepAsync(account, method, secondStepCode))
            {
                await accounts.AccessFailedAsync(account);
                return new SignInResult(SignInOutcome.InvalidCredentials);
            }
        }

        await accounts.ResetAccessFailedCountAsync(account);
        return new SignInResult(SignInOutcome.Succeeded, ToIdentity(account, account.TwoFactorEnabled));
    }

    public async Task<bool> ExistsAsync(Guid accountId) => await accounts.FindByIdAsync(accountId.ToString()) is not null;

    public async Task<bool> EmailExistsAsync(string email) => await accounts.FindByEmailAsync(email) is not null;

    public async Task<MfaStatus?> GetMfaStatusAsync(Guid accountId)
    {
        var account = await accounts.FindByIdAsync(accountId.ToString());
        if (account is null) return null;
        return account.TwoFactorEnabled
            ? new MfaStatus(true, account.TwoFactorMethod ?? TwoFactorMethods.Authenticator, await accounts.CountRecoveryCodesAsync(account))
            : new MfaStatus(false, null, 0);
    }

    public async Task<MfaEnrollment?> BeginAuthenticatorEnrollmentAsync(Guid accountId)
    {
        var account = await accounts.FindByIdAsync(accountId.ToString());
        if (account is null || account.TwoFactorEnabled) return null;

        // Keep a pending key stable: the person may reload the page after adding it to their app.
        var key = await accounts.GetAuthenticatorKeyAsync(account);
        if (string.IsNullOrEmpty(key))
        {
            await accounts.ResetAuthenticatorKeyAsync(account);
            key = await accounts.GetAuthenticatorKeyAsync(account)
                  ?? throw new InvalidOperationException("Authenticator key was not created.");
        }
        var label = Uri.EscapeDataString($"{AuthenticatorIssuer}:{account.Email}");
        var uri = $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString(AuthenticatorIssuer)}&digits=6";
        return new MfaEnrollment(key, uri);
    }

    public async Task<EmailCode?> BeginEmailEnrollmentAsync(Guid accountId)
    {
        var account = await accounts.FindByIdAsync(accountId.ToString());
        if (account is null || account.TwoFactorEnabled || !account.EmailConfirmed) return null;
        return new EmailCode(account.Email!, await accounts.GenerateTwoFactorTokenAsync(account, EmailProvider));
    }

    public async Task<IReadOnlyList<string>?> CompleteEnrollmentAsync(Guid accountId, string method, string code)
    {
        var account = await accounts.FindByIdAsync(accountId.ToString());
        if (account is null || account.TwoFactorEnabled) return null;
        var provider = method == TwoFactorMethods.Email ? EmailProvider : AuthenticatorProvider;
        if (!await accounts.VerifyTwoFactorTokenAsync(account, provider, Digits(code))) return null;

        account.TwoFactorMethod = method;
        if (!(await accounts.SetTwoFactorEnabledAsync(account, true)).Succeeded) return null;
        return [.. await accounts.GenerateNewTwoFactorRecoveryCodesAsync(account, RecoveryCodeCount) ?? []];
    }

    public async Task<EmailCode?> CreateEmailSecondStepCodeAsync(Guid accountId)
    {
        var account = await accounts.FindByIdAsync(accountId.ToString());
        if (account is not { TwoFactorEnabled: true, TwoFactorMethod: TwoFactorMethods.Email }) return null;
        return new EmailCode(account.Email!, await accounts.GenerateTwoFactorTokenAsync(account, EmailProvider));
    }

    public async Task<bool> DisableMfaAsync(Guid accountId, string password, string code)
    {
        var account = await accounts.FindByIdAsync(accountId.ToString());
        if (account is null || !account.TwoFactorEnabled || await accounts.IsLockedOutAsync(account)) return false;
        var method = account.TwoFactorMethod ?? TwoFactorMethods.Authenticator;
        if (!await accounts.CheckPasswordAsync(account, password) || !await VerifySecondStepAsync(account, method, code))
        {
            await accounts.AccessFailedAsync(account);
            return false;
        }

        account.TwoFactorMethod = null;
        await accounts.SetTwoFactorEnabledAsync(account, false);
        await accounts.ResetAuthenticatorKeyAsync(account); // the old authenticator entry stops working
        await accounts.GenerateNewTwoFactorRecoveryCodesAsync(account, 0);
        return true;
    }

    /// <summary>Accepts the current code for the account's method, or an unused recovery code.</summary>
    private async Task<bool> VerifySecondStepAsync(Account account, string method, string code)
    {
        var provider = method == TwoFactorMethods.Email ? EmailProvider : AuthenticatorProvider;
        var digits = Digits(code);
        if (digits.Length is > 0 and <= 8 && await accounts.VerifyTwoFactorTokenAsync(account, provider, digits)) return true;
        return (await accounts.RedeemTwoFactorRecoveryCodeAsync(account, code.Trim())).Succeeded;
    }

    /// <summary>People paste codes with spaces or dashes.</summary>
    private static string Digits(string code) => new([.. code.Where(char.IsAsciiDigit)]);

    private static ExternalIdentity ToIdentity(Account account, bool hasMfa) =>
        new(account.Id.ToString(), account.Email!, account.DisplayName, hasMfa);
}
