using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

namespace Marketplace.Modules.Providers.DataObjects;

/// <summary>
/// Kinds of provider (individual, organization, future kinds) and what each may do.
/// Rows are data, so a new kind needs no code change.
/// </summary>
public sealed class ProviderTypeDefinition
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Maximum members including the owner; null for unlimited.</summary>
    public int? MaxMembers { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>The tenant: one business, whether a sole individual or an organization. Public profile data only.</summary>
public sealed class Provider : ITenantRoot
{
    public Guid Id { get; set; }
    public string TypeKey { get; set; } = "";
    public string Slug { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? About { get; set; }
    public ProviderStatus Status { get; set; }
    /// <summary>IANA time zone id, for example America/Chicago.</summary>
    public string TimeZoneId { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>Where a provider works. Public at city/postal-code precision; never a private address.</summary>
public sealed class ProviderLocation : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public string City { get; set; } = "";
    public string Region { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string CountryCode { get; set; } = "";
    /// <summary>Approximate centre of the service area (WGS 84).</summary>
    public Point Position { get; set; } = Point.Empty;
    public int ServiceRadiusMeters { get; set; }
    public bool IsPrimary { get; set; }
}

/// <summary>Private verification data. Never returned by public endpoints.</summary>
public sealed class ProviderVerification : ITenantPrivate
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public VerificationStatus Status { get; set; }
    public string? LegalName { get; set; }
    public string? LicenseNumber { get; set; }
    public string? InsuranceReference { get; set; }
    public DateTimeOffset? SubmittedAtUtc { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public string? ReviewReason { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
}

/// <summary>Links a user to a provider with a role. A user may belong to several providers.</summary>
public sealed class Membership : ITenantPrivate
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public Guid UserId { get; set; }
    public ProviderRole Role { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>A storefront address a provider used before, kept so old links keep working.</summary>
public sealed class ProviderSlugHistory : ITenantScoped
{
    public string Slug { get; set; } = "";
    public Guid ProviderId { get; set; }
    public DateTimeOffset RetiredAtUtc { get; set; }
}

internal sealed class ProviderSlugHistoryConfiguration : IEntityTypeConfiguration<ProviderSlugHistory>
{
    public void Configure(EntityTypeBuilder<ProviderSlugHistory> builder)
    {
        builder.ToTable("ProviderSlugHistory", "providers");
        builder.HasKey(h => h.Slug);
        builder.Property(h => h.Slug).HasMaxLength(Slug.MaxLength);
        builder.HasIndex(h => h.ProviderId);
        builder.HasOne<Provider>().WithMany().HasForeignKey(h => h.ProviderId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProviderTypeDefinitionConfiguration : IEntityTypeConfiguration<ProviderTypeDefinition>
{
    public void Configure(EntityTypeBuilder<ProviderTypeDefinition> builder)
    {
        builder.ToTable("ProviderTypes", "providers");
        builder.HasKey(t => t.Key);
        builder.Property(t => t.Key).HasMaxLength(40);
        builder.Property(t => t.Name).HasMaxLength(100);
        builder.Property(t => t.Description).HasMaxLength(500);
    }
}

internal sealed class ProviderConfiguration : IEntityTypeConfiguration<Provider>
{
    public void Configure(EntityTypeBuilder<Provider> builder)
    {
        builder.ToTable("Providers", "providers");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.TypeKey).HasMaxLength(40);
        builder.Property(p => p.Slug).HasMaxLength(Slug.MaxLength);
        builder.Property(p => p.DisplayName).HasMaxLength(ProviderRules.MaxNameLength);
        builder.Property(p => p.About).HasMaxLength(ProviderRules.MaxAboutLength);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.TimeZoneId).HasMaxLength(64);
        builder.Property(p => p.RowVersion).IsRowVersion();
        builder.HasIndex(p => p.Slug).IsUnique();
        builder.HasIndex(p => p.Status);
        builder.HasOne<ProviderTypeDefinition>().WithMany().HasForeignKey(p => p.TypeKey).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProviderLocationConfiguration : IEntityTypeConfiguration<ProviderLocation>
{
    public void Configure(EntityTypeBuilder<ProviderLocation> builder)
    {
        builder.ToTable("ProviderLocations", "providers");
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.City).HasMaxLength(100);
        builder.Property(l => l.Region).HasMaxLength(100);
        builder.Property(l => l.PostalCode).HasMaxLength(20);
        builder.Property(l => l.CountryCode).HasMaxLength(2).IsFixedLength();
        builder.Property(l => l.Position).HasColumnType("geography");
        builder.HasIndex(l => l.ProviderId);
        builder.HasIndex(l => l.PostalCode);
        builder.HasOne<Provider>().WithMany().HasForeignKey(l => l.ProviderId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProviderVerificationConfiguration : IEntityTypeConfiguration<ProviderVerification>
{
    public void Configure(EntityTypeBuilder<ProviderVerification> builder)
    {
        builder.ToTable("ProviderVerifications", "providers");
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.LegalName).HasMaxLength(200);
        builder.Property(v => v.LicenseNumber).HasMaxLength(100);
        builder.Property(v => v.InsuranceReference).HasMaxLength(100);
        builder.Property(v => v.ReviewReason).HasMaxLength(1000);
        builder.HasIndex(v => v.ProviderId).IsUnique();
        builder.HasIndex(v => v.Status);
        builder.HasOne<Provider>().WithMany().HasForeignKey(v => v.ProviderId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable("Memberships", "providers");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(m => new { m.ProviderId, m.UserId }).IsUnique();
        builder.HasIndex(m => m.UserId);
        builder.HasOne<Provider>().WithMany().HasForeignKey(m => m.ProviderId).OnDelete(DeleteBehavior.Cascade);
    }
}
