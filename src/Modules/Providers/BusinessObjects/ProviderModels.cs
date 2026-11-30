using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Providers.BusinessObjects;

public enum ProviderStatus
{
    /// <summary>Being set up; not visible to consumers.</summary>
    Draft = 0,
    /// <summary>Submitted and waiting for an admin decision.</summary>
    PendingReview = 1,
    /// <summary>Verified and publicly visible.</summary>
    Active = 2,
    /// <summary>Hidden by an admin; records are kept.</summary>
    Suspended = 3,
}

public enum VerificationStatus
{
    NotSubmitted = 0,
    Pending = 1,
    Approved = 2,
    Rejected = 3,
}

public sealed record ProviderType(string Key, string Name, string Description, int? MaxMembers)
{
    public bool AllowsAnotherMember(int currentMembers) => MaxMembers is null || currentMembers < MaxMembers;
}

public sealed record ServiceArea(string City, string Region, string PostalCode, string CountryCode, int ServiceRadiusMeters);

/// <summary>What anyone may see about an active provider.</summary>
public sealed record ProviderPublicProfile(
    Guid Id, string Slug, string DisplayName, string? About, string TypeKey, string TypeName,
    bool IsVerified, IReadOnlyList<ServiceArea> ServiceAreas);

public sealed record ProviderSummary(
    Guid Id, string Slug, string DisplayName, string TypeKey, ProviderStatus Status, ProviderRole? MyRole);

public sealed record VerificationDetails(
    VerificationStatus Status, string? LegalName, string? LicenseNumber, string? InsuranceReference,
    DateTimeOffset? SubmittedAtUtc, string? ReviewReason, DateTimeOffset? ReviewedAtUtc);

/// <summary>What members of a provider see. Verification is included for owners and platform staff only.</summary>
public sealed record ProviderWorkspace(
    Guid Id, string Slug, string DisplayName, string? About, string TypeKey, ProviderStatus Status,
    string TimeZoneId, ProviderRole? MyRole, string RowVersion, VerificationDetails? Verification);

public sealed record ProviderAdminSummary(
    Guid Id, string Slug, string DisplayName, string TypeKey, ProviderStatus Status,
    VerificationStatus VerificationStatus, DateTimeOffset CreatedAtUtc);

public sealed record ProviderMember(Guid UserId, string Email, string DisplayName, ProviderRole Role, DateTimeOffset JoinedAtUtc);

public sealed record NewProvider(string? TypeKey, string? DisplayName, string? TimeZoneId);

public sealed record ProviderProfileChanges(string? DisplayName, string? About, string? TimeZoneId, string? RowVersion);

public static class ProviderRules
{
    public const int MaxNameLength = 120;
    public const int MaxAboutLength = 2000;

    public static void ValidateProfile(ValidationErrors errors, string? displayName, string? about, string? timeZoneId)
    {
        errors.Required("displayName", displayName, MaxNameLength).Optional("about", about, MaxAboutLength);
        if (string.IsNullOrWhiteSpace(timeZoneId)) errors.Add("timeZoneId", "Required.");
        else if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _)) errors.Add("timeZoneId", "Unknown time zone.");
    }

    public static byte[] ParseRowVersion(string? rowVersion)
    {
        if (!string.IsNullOrEmpty(rowVersion))
        {
            var buffer = new byte[8];
            if (Convert.TryFromBase64String(rowVersion, buffer, out var written) && written == 8) return buffer;
        }
        throw Errors.Invalid("rowVersion", "Send the rowVersion you last read.");
    }
}
