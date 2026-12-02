using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Payments.DataObjects;

/// <summary>
/// The payment for one booking. Created by the consumer's checkout and updated only from
/// verified processor events, so it is a marketplace record rather than a tenant row.
/// </summary>
public sealed class Payment
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Guid ConsumerUserId { get; set; }
    public Guid ProviderId { get; set; }
    public long Amount { get; set; }
    public long RefundedAmount { get; set; }
    public string Currency { get; set; } = "";
    public PaymentStatus Status { get; set; }
    public string Processor { get; set; } = "";
    public string ProcessorIntentId { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>A processor event that has been handled. The primary key makes a repeated delivery a no-op.</summary>
public sealed class PaymentEvent
{
    public string EventId { get; set; } = "";
    public string Type { get; set; } = "";
    public Guid? PaymentId { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; }
}

/// <summary>Append-only record of money taken (positive) or returned (negative). Never updated.</summary>
public sealed class LedgerEntry
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public Guid BookingId { get; set; }
    public LedgerEntryType Type { get; set; }
    public long Amount { get; set; }
    public string Currency { get; set; } = "";
    /// <summary>The processor's event or refund id this entry came from.</summary>
    public string ProcessorReference { get; set; } = "";
    public DateTimeOffset OccurredAtUtc { get; set; }
}

/// <summary>Whether the processor can pay a provider. Private to the provider and platform staff.</summary>
public sealed class PayoutAccount : ITenantPrivate
{
    public Guid ProviderId { get; set; }
    public string Processor { get; set; } = "";
    public string ProcessorAccountId { get; set; } = "";
    public PayoutStatus Status { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", "payments");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Processor).HasMaxLength(40);
        builder.Property(p => p.ProcessorIntentId).HasMaxLength(100);
        builder.Property(p => p.RowVersion).IsRowVersion();
        builder.HasIndex(p => p.BookingId).IsUnique();
        builder.HasIndex(p => p.ProcessorIntentId).IsUnique();
    }
}

internal sealed class PaymentEventConfiguration : IEntityTypeConfiguration<PaymentEvent>
{
    public void Configure(EntityTypeBuilder<PaymentEvent> builder)
    {
        builder.ToTable("PaymentEvents", "payments");
        builder.HasKey(e => e.EventId);
        builder.Property(e => e.EventId).HasMaxLength(100);
        builder.Property(e => e.Type).HasMaxLength(100);
    }
}

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("LedgerEntries", "payments");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(e => e.ProcessorReference).HasMaxLength(100);
        builder.HasIndex(e => e.BookingId);
        // One ledger line per processor reference: a replayed event cannot be booked twice.
        builder.HasIndex(e => new { e.PaymentId, e.Type, e.ProcessorReference }).IsUnique();
        builder.HasOne<Payment>().WithMany().HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PayoutAccountConfiguration : IEntityTypeConfiguration<PayoutAccount>
{
    public void Configure(EntityTypeBuilder<PayoutAccount> builder)
    {
        builder.ToTable("PayoutAccounts", "payments");
        builder.HasKey(a => a.ProviderId);
        builder.Property(a => a.ProviderId).ValueGeneratedNever();
        builder.Property(a => a.Processor).HasMaxLength(40);
        builder.Property(a => a.ProcessorAccountId).HasMaxLength(100);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
    }
}
