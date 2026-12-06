using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Notifications.DataObjects;

/// <summary>
/// One message handed to the email service for one person. The unique key makes a repeated
/// delivery of the same event send nothing twice. It records that a message was sent, never
/// its words or the address it went to.
/// </summary>
public sealed class NotificationDelivery
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public string Kind { get; set; } = "";
    public Guid RecipientUserId { get; set; }
    public DateTimeOffset SentAtUtc { get; set; }
}

internal sealed class NotificationDeliveryConfiguration : IEntityTypeConfiguration<NotificationDelivery>
{
    public void Configure(EntityTypeBuilder<NotificationDelivery> builder)
    {
        builder.ToTable("Deliveries", "notifications");
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Kind).HasMaxLength(60);
        builder.HasIndex(d => new { d.EventId, d.Kind, d.RecipientUserId }).IsUnique();
        builder.HasIndex(d => new { d.RecipientUserId, d.SentAtUtc });
    }
}
