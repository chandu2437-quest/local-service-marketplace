using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Catalog.DataObjects;

/// <summary>
/// A provider's time-limited discount on one of its services. Public once published, like
/// the service itself. Its terms never change: a provider ends a deal and makes a new one.
/// </summary>
public sealed class Deal : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public Guid ServiceId { get; set; }
    public string Title { get; set; } = "";
    public int PercentOff { get; set; }
    public DateTimeOffset StartsAtUtc { get; set; }
    public DateTimeOffset EndsAtUtc { get; set; }
    /// <summary>Set when the provider ended it early, or when it was noticed to have run out.</summary>
    public DateTimeOffset? EndedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

internal sealed class DealConfiguration : IEntityTypeConfiguration<Deal>
{
    public void Configure(EntityTypeBuilder<Deal> builder)
    {
        builder.ToTable("Deals", "catalog");
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Title).HasMaxLength(DealRules.MaxTitleLength);
        builder.HasIndex(d => new { d.ProviderId, d.EndsAtUtc });
        // One deal at a time per service, so a price never has two discounts.
        builder.HasIndex(d => d.ServiceId).IsUnique().HasFilter("[EndedAtUtc] IS NULL").HasDatabaseName("UX_Deals_OneOpenPerService");
        builder.HasOne<Service>().WithMany().HasForeignKey(d => d.ServiceId).OnDelete(DeleteBehavior.Restrict);
    }
}
