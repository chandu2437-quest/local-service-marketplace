using Marketplace.Modules.Requests.BusinessObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Requests.DataObjects;

/// <summary>
/// Something a consumer wants done, published for offers. Created by a consumer about
/// several providers, so (like quotes and bookings) it is a marketplace record rather than
/// a tenant row; the request managers decide who may read what. The location is a postal
/// code area, never an address.
/// </summary>
public sealed class ServiceRequest
{
    public Guid Id { get; set; }
    public Guid ConsumerUserId { get; set; }
    public Guid CategoryId { get; set; }
    /// <summary>The category's name when asked, so the request still reads correctly after a rename.</summary>
    public string CategoryName { get; set; } = "";
    public string Description { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string City { get; set; } = "";
    public string Region { get; set; } = "";
    public string CountryCode { get; set; } = "";
    /// <summary>Centre of the postal code area, kept so more providers can be invited later.</summary>
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public long? BudgetMin { get; set; }
    public long? BudgetMax { get; set; }
    public string Currency { get; set; } = "";
    public RequestStatus Status { get; set; }
    public Guid? AcceptedOfferId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    /// <summary>When providers were last looked for.</summary>
    public DateTimeOffset? LastMatchedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>A provider invited to make an offer on a request.</summary>
public sealed class RequestMatch
{
    public Guid RequestId { get; set; }
    public Guid ProviderId { get; set; }
    public MatchStatus Status { get; set; }
    public DateTimeOffset MatchedAtUtc { get; set; }
}

/// <summary>A provider's price for a request. Its terms never change; only its status does.</summary>
public sealed class Offer
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public Guid ProviderId { get; set; }
    public Guid ServiceId { get; set; }
    public string ServiceName { get; set; } = "";
    public string ProviderName { get; set; } = "";
    public long Amount { get; set; }
    public string Currency { get; set; } = "";
    public int DurationMinutes { get; set; }
    public string Included { get; set; } = "";
    public string? Exclusions { get; set; }
    public DateTimeOffset ValidUntilUtc { get; set; }
    public OfferStatus Status { get; set; }
    /// <summary>The price frozen when the offer was accepted.</summary>
    public Guid? QuoteId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> builder)
    {
        builder.ToTable("Requests", "requests");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.CategoryName).HasMaxLength(100);
        builder.Property(r => r.Description).HasMaxLength(RequestRules.MaxDescriptionLength);
        builder.Property(r => r.PostalCode).HasMaxLength(20);
        builder.Property(r => r.City).HasMaxLength(100);
        builder.Property(r => r.Region).HasMaxLength(100);
        builder.Property(r => r.CountryCode).HasMaxLength(2).IsFixedLength();
        builder.Property(r => r.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.RowVersion).IsRowVersion();
        builder.HasIndex(r => new { r.ConsumerUserId, r.CreatedAtUtc });
        builder.HasIndex(r => new { r.Status, r.ExpiresAtUtc });
    }
}

internal sealed class RequestMatchConfiguration : IEntityTypeConfiguration<RequestMatch>
{
    public void Configure(EntityTypeBuilder<RequestMatch> builder)
    {
        builder.ToTable("RequestMatches", "requests");
        builder.HasKey(m => new { m.RequestId, m.ProviderId });
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasOne<ServiceRequest>().WithMany().HasForeignKey(m => m.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(m => new { m.ProviderId, m.MatchedAtUtc });
    }
}

internal sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        builder.ToTable("Offers", "requests");
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.ServiceName).HasMaxLength(100);
        builder.Property(o => o.ProviderName).HasMaxLength(120);
        builder.Property(o => o.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(o => o.Included).HasMaxLength(RequestRules.MaxOfferTextLength);
        builder.Property(o => o.Exclusions).HasMaxLength(RequestRules.MaxOfferTextLength);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.RowVersion).IsRowVersion();
        builder.HasOne<ServiceRequest>().WithMany().HasForeignKey(o => o.RequestId).OnDelete(DeleteBehavior.Restrict);
        // The database itself guarantees one accepted offer per request, whatever races happen above it.
        builder.HasIndex(o => o.RequestId).IsUnique().HasFilter("[Status] = 'Accepted'").HasDatabaseName("UX_Offers_OneAcceptedPerRequest");
        // And one live offer per provider per request.
        builder.HasIndex(o => new { o.RequestId, o.ProviderId }).IsUnique().HasFilter("[Status] IN ('Sent', 'Accepted')")
            .HasDatabaseName("UX_Offers_OneLivePerProvider");
        builder.HasIndex(o => new { o.ProviderId, o.CreatedAtUtc });
        builder.HasIndex(o => o.QuoteId);
    }
}
