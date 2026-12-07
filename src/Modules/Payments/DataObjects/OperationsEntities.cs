using Marketplace.Modules.Payments.BusinessObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Payments.DataObjects;

/// <summary>
/// A refund an admin asked for outside the cancellation policy. Kept whatever becomes of
/// it, so who asked, who approved and why can always be shown.
/// </summary>
public sealed class RefundRequest
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public Guid BookingId { get; set; }
    public long Amount { get; set; }
    public string Currency { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>The support case this refund settles, if any.</summary>
    public Guid? CaseId { get; set; }
    public RefundRequestStatus Status { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateTimeOffset RequestedAtUtc { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public DateTimeOffset? DecidedAtUtc { get; set; }
    public string? DecisionReason { get; set; }
    public string? ProcessorRefundId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>One pass of reconciliation and what it covered.</summary>
public sealed class ReconciliationRun
{
    public Guid Id { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset FinishedAtUtc { get; set; }
    /// <summary>schedule or manual.</summary>
    public string Trigger { get; set; } = "";
    public int PaymentsChecked { get; set; }
    /// <summary>How many of them the processor was asked about.</summary>
    public int ProcessorChecked { get; set; }
    /// <summary>The processor stopped answering part-way, so the rest was checked against the ledger only.</summary>
    public bool ProcessorUnavailable { get; set; }
    /// <summary>There were more payments in the window than one run checks.</summary>
    public bool Truncated { get; set; }
    public int FindingCount { get; set; }
    public long ChargedTotal { get; set; }
    public long RefundedTotal { get; set; }
    public string Currency { get; set; } = "";
}

/// <summary>Something a reconciliation run found wrong with one payment. Belongs to its run; never updated.</summary>
public sealed class ReconciliationFinding
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid PaymentId { get; set; }
    public Guid BookingId { get; set; }
    public ReconciliationFindingKind Kind { get; set; }
    public string Detail { get; set; } = "";
}

internal sealed class RefundRequestConfiguration : IEntityTypeConfiguration<RefundRequest>
{
    public void Configure(EntityTypeBuilder<RefundRequest> builder)
    {
        builder.ToTable("RefundRequests", "payments");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(r => r.Reason).HasMaxLength(RefundRules.MaxReasonLength);
        builder.Property(r => r.DecisionReason).HasMaxLength(RefundRules.MaxReasonLength);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.ProcessorRefundId).HasMaxLength(100);
        builder.Property(r => r.RowVersion).IsRowVersion();
        builder.HasIndex(r => r.BookingId);
        builder.HasIndex(r => new { r.Status, r.RequestedAtUtc });
        builder.HasOne<Payment>().WithMany().HasForeignKey(r => r.PaymentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReconciliationRunConfiguration : IEntityTypeConfiguration<ReconciliationRun>
{
    public void Configure(EntityTypeBuilder<ReconciliationRun> builder)
    {
        builder.ToTable("ReconciliationRuns", "payments");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Trigger).HasMaxLength(20);
        builder.Property(r => r.Currency).HasMaxLength(3);
        builder.HasIndex(r => r.StartedAtUtc);
    }
}

internal sealed class ReconciliationFindingConfiguration : IEntityTypeConfiguration<ReconciliationFinding>
{
    public void Configure(EntityTypeBuilder<ReconciliationFinding> builder)
    {
        builder.ToTable("ReconciliationFindings", "payments");
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Kind).HasConversion<string>().HasMaxLength(40);
        builder.Property(f => f.Detail).HasMaxLength(500);
        builder.HasOne<ReconciliationRun>().WithMany().HasForeignKey(f => f.RunId).OnDelete(DeleteBehavior.Cascade);
    }
}
