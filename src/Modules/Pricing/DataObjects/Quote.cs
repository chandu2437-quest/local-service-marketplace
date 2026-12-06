using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Pricing.DataObjects;

/// <summary>
/// A price a consumer was shown, frozen: the rule version, the answers, the lines and the
/// total, valid until it expires. Rows are never updated. A quote belongs to the marketplace
/// (it is created by consumers and guests about a provider), so it is not tenant-scoped;
/// who may read one is decided by the quote manager.
/// </summary>
public sealed class Quote
{
    public Guid Id { get; set; }
    public Guid ServiceId { get; set; }
    public Guid ProviderId { get; set; }
    public Guid CategoryId { get; set; }
    /// <summary>Null when the provider stated the price themselves (an accepted offer) instead of price rules producing it.</summary>
    public Guid? PriceVersionId { get; set; }
    /// <summary>The accepted offer the price comes from, if any.</summary>
    public Guid? SourceOfferId { get; set; }
    public int PriceVersion { get; set; }
    /// <summary>Null when a guest asked.</summary>
    public Guid? ConsumerUserId { get; set; }

    // Names as they were when quoted, so the quote still reads correctly after renames.
    public string ServiceName { get; set; } = "";
    public string ProviderName { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public int DurationMinutes { get; set; }

    /// <summary>The answers with their labels, in schema order.</summary>
    public string ScopeJson { get; set; } = "";
    /// <summary>The validated answers by key, as the pricing engine received them.</summary>
    public string InputsJson { get; set; } = "";
    public string AddOnsJson { get; set; } = "";
    public string LinesJson { get; set; } = "";
    public string Currency { get; set; } = "";
    public long Subtotal { get; set; }
    public bool MinimumApplied { get; set; }
    /// <summary>Null until tax can be calculated (it is settled at checkout).</summary>
    public long? TaxAmount { get; set; }
    public long Total { get; set; }

    /// <summary>Approximate service location: postal code level only.</summary>
    public string PostalCode { get; set; } = "";
    public string City { get; set; } = "";
    public string Region { get; set; } = "";

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}

internal sealed class QuoteConfiguration : IEntityTypeConfiguration<Quote>
{
    public void Configure(EntityTypeBuilder<Quote> builder)
    {
        builder.ToTable("Quotes", "pricing");
        builder.Property(q => q.Id).ValueGeneratedNever();
        builder.Property(q => q.ServiceName).HasMaxLength(100);
        builder.Property(q => q.ProviderName).HasMaxLength(120);
        builder.Property(q => q.CategoryName).HasMaxLength(100);
        builder.Property(q => q.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(q => q.PostalCode).HasMaxLength(20);
        builder.Property(q => q.City).HasMaxLength(100);
        builder.Property(q => q.Region).HasMaxLength(100);
        builder.HasIndex(q => new { q.ConsumerUserId, q.CreatedAtUtc });
        builder.HasIndex(q => new { q.ProviderId, q.CreatedAtUtc });
        builder.HasIndex(q => q.SourceOfferId).IsUnique().HasFilter("[SourceOfferId] IS NOT NULL");
    }
}
