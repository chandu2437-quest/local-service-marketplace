using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.SharedKernel.Auth;

namespace Marketplace.Modules.Providers.Contracts;

public sealed record ProviderTypeResponse(string Key, string Name, string Description, int? MaxMembers);

public sealed record ServiceAreaResponse(string City, string Region, string PostalCode, string CountryCode, int ServiceRadiusMeters);

public sealed record ProviderPublicProfileResponse(
    Guid Id, string Slug, string DisplayName, string? About, string TypeKey, string TypeName,
    bool IsVerified, IReadOnlyList<ServiceAreaResponse> ServiceAreas);

public sealed record ProviderSummaryResponse(
    Guid Id, string Slug, string DisplayName, string TypeKey, ProviderStatus Status, ProviderRole? MyRole);

public sealed record VerificationResponse(
    VerificationStatus Status, string? LegalName, string? LicenseNumber, string? InsuranceReference,
    DateTimeOffset? SubmittedAtUtc, string? ReviewReason, DateTimeOffset? ReviewedAtUtc);

public sealed record ProviderWorkspaceResponse(
    Guid Id, string Slug, string DisplayName, string? About, string TypeKey, ProviderStatus Status,
    string TimeZoneId, ProviderRole? MyRole, string RowVersion, VerificationResponse? Verification);

public sealed record ProviderAdminSummaryResponse(
    Guid Id, string Slug, string DisplayName, string TypeKey, ProviderStatus Status,
    VerificationStatus VerificationStatus, DateTimeOffset CreatedAtUtc);

public sealed record CreateProviderRequest(string? TypeKey, string? DisplayName, string? TimeZoneId);

public sealed record UpdateProviderProfileRequest(string? DisplayName, string? About, string? TimeZoneId, string? RowVersion);

public sealed record ProviderMemberResponse(Guid UserId, string Email, string DisplayName, ProviderRole Role, DateTimeOffset JoinedAtUtc);

public sealed record AddProviderMemberRequest(string? Email, ProviderRole Role);
