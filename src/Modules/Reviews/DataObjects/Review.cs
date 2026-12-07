using Marketplace.Modules.Reviews.BusinessObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Reviews.DataObjects;

/// <summary>
/// A customer's review of one completed booking. Written by a consumer about a provider, so
/// (like bookings) it is a marketplace record, not a tenant row: a provider cannot change it.
/// </summary>
public sealed class Review
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Guid ProviderId { get; set; }
    public Guid ConsumerUserId { get; set; }
    /// <summary>1 (poor) to 5 (excellent).</summary>
    public int Rating { get; set; }
    public string? Text { get; set; }
    /// <summary>How the author is shown ("Erin E."), fixed when the review was written.</summary>
    public string AuthorName { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public ReviewStatus Status { get; set; }
    public string? HiddenReason { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

internal sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToTable("Reviews", "reviews", table => table.HasCheckConstraint("CK_Reviews_Rating", "[Rating] BETWEEN 1 AND 5"));
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Text).HasMaxLength(ReviewRules.MaxTextLength);
        builder.Property(r => r.AuthorName).HasMaxLength(80);
        builder.Property(r => r.ServiceName).HasMaxLength(100);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.HiddenReason).HasMaxLength(ReviewRules.MaxReasonLength);
        // One review per booking: the booking is what makes a review verified.
        builder.HasIndex(r => r.BookingId).IsUnique().HasDatabaseName("UX_Reviews_OnePerBooking");
        builder.HasIndex(r => new { r.ProviderId, r.Status, r.CreatedAtUtc });
    }
}
