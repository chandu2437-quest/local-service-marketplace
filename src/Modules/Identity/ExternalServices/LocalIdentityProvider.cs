using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.DataObjects;
using Microsoft.AspNetCore.Identity;

namespace Marketplace.Modules.Identity.ExternalServices;

public enum SignInOutcome
{
    Succeeded,
    /// <summary>Unknown email, wrong password, wrong code or locked out. Deliberately not distinguished.</summary>
    InvalidCredentials,
    /// <summary>Password was correct; an authenticator code is needed.</summary>
    MfaRequired,
}

public sealed record SignInResult(SignInOutcome Outcome, ExternalIdentity? Identity = null);

public sealed record RegistrationResult(ExternalIdentity? Identity, IReadOnlyDictionary<string, string[]> Errors)
{
    public bool Succeeded => Identity is not null;
}

/// <summary>
/// The platform's own identity provider, backed by ASP.NET Core Identity: password hashing,
/// lockout and authenticator-app MFA. An external provider (for example Okta) replaces this
/// adapter; nothing outside the Identity module depends on it.
/// </summary>
public interface ILocalIdentityProvider
{
    Task<RegistrationResult> RegisterAsync(string email, string password, string displayName, Guid? accountId = null);
    Task<SignInResult> SignInAsync(string email, string password, string? twoFactorCode);
    Task<bool> ExistsAsync(Guid accountId);
    /// <summary>Returns null when the account does not exist or already has MFA enabled.</summary>
    Task<MfaEnrollment?> BeginMfaEnrollmentAsync(Guid accountId);
    Task<bool> CompleteMfaEnrollmentAsync(Guid accountId, string code);
}

internal sealed class LocalIdentityProvider(UserManager<Account> accounts) : ILocalIdentityProvider
{
    public const string AuthenticatorIssuer = "Local Services";
    private static readonly string AuthenticatorProvider = TokenOptions.DefaultAuthenticatorProvider;

    public async Task<RegistrationResult> RegisterAsync(string email, string password, string displayName, Guid? accountId = null)
    {
        var account = new Account
        {
            Id = accountId ?? Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = displayName,
        };
        var result = await accounts.CreateAsync(account, password);
        if (result.Succeeded) return new RegistrationResult(ToIdentity(account), new Dictionary<string, string[]>());

        var errors = result.Errors
            .Where(e => e.Code != nameof(IdentityErrorDescriber.DuplicateUserName)) // same message as DuplicateEmail
            .GroupBy(e => e.Code.StartsWith("Password", StringComparison.Ordinal) ? "password" : "email")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
        if (errors.Count == 0) errors["email"] = ["This email is already registered."];
        return new RegistrationResult(null, errors);
    }

    public async Task<SignInResult> SignInAsync(string email, string password, string? twoFactorCode)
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

        if (account.TwoFactorEnabled)
        {
            if (string.IsNullOrWhiteSpace(twoFactorCode)) return new SignInResult(SignInOutcome.MfaRequired);
            if (!await accounts.VerifyTwoFactorTokenAsync(account, AuthenticatorProvider, NormalizeCode(twoFactorCode)))
            {
                await accounts.AccessFailedAsync(account);
                return new SignInResult(SignInOutcome.InvalidCredentials);
            }
        }

        await accounts.ResetAccessFailedCountAsync(account);
        return new SignInResult(SignInOutcome.Succeeded, ToIdentity(account));
    }

    public async Task<bool> ExistsAsync(Guid accountId) => await accounts.FindByIdAsync(accountId.ToString()) is not null;

    public async Task<MfaEnrollment?> BeginMfaEnrollmentAsync(Guid accountId)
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

    public async Task<bool> CompleteMfaEnrollmentAsync(Guid accountId, string code)
    {
        var account = await accounts.FindByIdAsync(accountId.ToString());
        if (account is null || account.TwoFactorEnabled) return false;
        if (!await accounts.VerifyTwoFactorTokenAsync(account, AuthenticatorProvider, NormalizeCode(code))) return false;
        return (await accounts.SetTwoFactorEnabledAsync(account, true)).Succeeded;
    }

    private static string NormalizeCode(string code) => code.Replace(" ", "").Replace("-", "");

    private static ExternalIdentity ToIdentity(Account account) =>
        new(account.Id.ToString(), account.Email!, account.DisplayName, account.TwoFactorEnabled);
}
