using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Catalog.DataObjects;

/// <summary>One thing a provider sells, in one category.</summary>
public sealed class Service : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public Guid CategoryId { get; set; }
    /// <summary>The category schema version this service's inputs and price rules were written against.</summary>
    public Guid SchemaId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int DurationMinutes { get; set; }
    public ServiceStatus Status { get; set; }
    /// <summary>Latest price version number; 0 when the service is quote-only.</summary>
    public int CurrentPriceVersion { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// An immutable set of price rules. Editing a price adds a version; bookings keep pointing
/// at the version they were quoted from.
/// </summary>
public sealed class ServicePriceVersion : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid ServiceId { get; set; }
    public Guid ProviderId { get; set; }
    public int Version { get; set; }
    public string RulesJson { get; set; } = "";
    public string Currency { get; set; } = "";
    public DateTimeOffset EffectiveAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

internal sealed class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.ToTable("Services", "catalog");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(ServiceRules.MaxNameLength);
        builder.Property(s => s.Description).HasMaxLength(ServiceRules.MaxDescriptionLength);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.RowVersion).IsRowVersion();
        builder.HasIndex(s => new { s.ProviderId, s.CategoryId, s.Status });
        builder.HasIndex(s => new { s.CategoryId, s.Status });
        builder.HasOne<Category>().WithMany().HasForeignKey(s => s.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceSchema>().WithMany().HasForeignKey(s => s.SchemaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServicePriceVersionConfiguration : IEntityTypeConfiguration<ServicePriceVersion>
{
    public void Configure(EntityTypeBuilder<ServicePriceVersion> builder)
    {
        builder.ToTable("ServicePriceVersions", "catalog");
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Currency).HasMaxLength(3).IsFixedLength();
        builder.HasIndex(v => new { v.ServiceId, v.Version }).IsUnique();
        builder.HasOne<Service>().WithMany().HasForeignKey(v => v.ServiceId).OnDelete(DeleteBehavior.Cascade);
    }
}
