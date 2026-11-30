using Marketplace.SharedKernel.Auth;

namespace Marketplace.Modules.Identity.BusinessObjects;

public sealed record UserAccount(Guid Id, string Email, string DisplayName, PlatformRole PlatformRole, DateTimeOffset CreatedAtUtc);

/// <summary>What an identity provider asserted about the caller in a verified token.</summary>
public sealed record ExternalIdentity(string Subject, string Email, string DisplayName, bool HasMfa)
{
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}

/// <summary>The signed-in user with the roles that are in effect for this request.</summary>
public sealed record CurrentUserProfile(
    UserAccount User, PlatformRole EffectivePlatformRole, bool HasMfa, IReadOnlyDictionary<Guid, ProviderRole> Memberships);

public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAtUtc);

public sealed record Registration(string? Email, string? Password, string? DisplayName);

public sealed record Credentials(string? Email, string? Password, string? TwoFactorCode);

/// <summary>What an authenticator app needs to enrol: the shared key and its otpauth URI.</summary>
public sealed record MfaEnrollment(string SharedKey, string AuthenticatorUri);

/// <summary>A fictional sample account available in local development.</summary>
public sealed record DemoAccount(string Email, string DisplayName, PlatformRole PlatformRole);

public sealed record DemoAccounts(string Password, IReadOnlyList<DemoAccount> Accounts);
