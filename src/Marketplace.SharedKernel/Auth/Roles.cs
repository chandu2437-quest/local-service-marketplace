namespace Marketplace.SharedKernel.Auth;

/// <summary>Platform-wide staff role. Stored on the user, never taken from a token claim.</summary>
public enum PlatformRole
{
    None = 0,
    /// <summary>Scoped read access and case handling. Cannot write tenant data.</summary>
    Support = 1,
    /// <summary>Verify, moderate, refund under policy.</summary>
    Admin = 2,
}

/// <summary>Role of a user inside one provider (tenant). Higher value implies more access.</summary>
public enum ProviderRole
{
    /// <summary>Assigned jobs and availability only.</summary>
    Staff = 1,
    /// <summary>Manages the organization, its listings and payouts.</summary>
    Owner = 2,
}

public static class Policies
{
    /// <summary>Admin or Support.</summary>
    public const string PlatformStaff = "platform-staff";
    /// <summary>Admin only; requires MFA when <c>Auth:RequireAdminMfa</c> is on.</summary>
    public const string PlatformAdmin = "platform-admin";
}

public static class RateLimitPolicies
{
    /// <summary>Stricter limit applied to sign-in endpoints.</summary>
    public const string Auth = "auth";
}
