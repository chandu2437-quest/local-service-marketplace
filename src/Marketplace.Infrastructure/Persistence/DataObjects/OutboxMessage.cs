using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Infrastructure.Persistence.DataObjects;

/// <summary>Transactional outbox row, delivered by the outbox dispatcher.</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public string Type { get; set; } = "";
    public string PayloadJson { get; set; } = "";
    public DateTimeOffset OccurredAtUtc { get; set; }
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public int Attempts { get; set; }
    /// <summary>The kind of the last failure (an exception type name), never its message.</summary>
    public string? LastError { get; set; }
    /// <summary>Earliest time of the next attempt after a failure.</summary>
    public DateTimeOffset? NextAttemptAtUtc { get; set; }
    /// <summary>Set when the event failed too often and was set aside for support.</summary>
    public DateTimeOffset? DeadLetteredAtUtc { get; set; }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages", "platform");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Type).HasMaxLength(200);
        builder.Property(e => e.LastError).HasMaxLength(2000);
        builder.HasIndex(e => new { e.ProcessedAtUtc, e.OccurredAtUtc });
    }
}
