using Marketplace.SharedKernel.Auth;

namespace Marketplace.Modules.Identity.Contracts;

public sealed record UserResponse(Guid Id, string Email, string DisplayName, PlatformRole PlatformRole, DateTimeOffset CreatedAtUtc);

public sealed record MembershipResponse(Guid ProviderId, ProviderRole Role);

/// <summary>The signed-in user. <c>PlatformRole</c> is the role in effect for this session.</summary>
public sealed record MeResponse(Guid Id, string Email, string DisplayName, PlatformRole PlatformRole,
    bool HasMfa, IReadOnlyList<MembershipResponse> Memberships);

public sealed record SetPlatformRoleRequest(PlatformRole Role, string? Reason);

public sealed record RegisterRequest(string? Email, string? Password, string? DisplayName);

public sealed record SignInRequest(string? Email, string? Password, string? TwoFactorCode);

public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAtUtc);

public sealed record RegistrationResponse(string Email, bool EmailConfirmationRequired);

public sealed record ConfirmEmailRequest(string? Email, string? Code);

public sealed record ResendEmailConfirmationRequest(string? Email);

/// <param name="Method">"authenticator" or "email"; null when two-step sign-in is off.</param>
public sealed record MfaStatusResponse(bool Enabled, string? Method, int RecoveryCodesLeft);

public sealed record MfaEnrollmentResponse(string SharedKey, string AuthenticatorUri);

public sealed record CompleteMfaEnrollmentRequest(string? Code);

/// <summary>One-time recovery codes. They are shown once and cannot be retrieved later.</summary>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> Codes);

public sealed record DisableMfaRequest(string? Password, string? Code);

public sealed record DemoAccountResponse(string Email, string DisplayName, PlatformRole PlatformRole);

public sealed record DemoAccountsResponse(string Password, IReadOnlyList<DemoAccountResponse> Accounts);
