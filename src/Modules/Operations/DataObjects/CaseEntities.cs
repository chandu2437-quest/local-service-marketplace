using Marketplace.Modules.Operations.BusinessObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Operations.DataObjects;

/// <summary>
/// A support case about a booking. Opened by the consumer, a member of the provider or
/// staff; worked by staff. A marketplace record, not a tenant row: only its opener and
/// platform staff ever read it.
/// </summary>
public sealed class SupportCase
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Guid ProviderId { get; set; }
    public CaseKind Kind { get; set; }
    public CaseStatus Status { get; set; }
    public string Description { get; set; } = "";
    public Guid OpenedByUserId { get; set; }
    public CaseParty OpenedAs { get; set; }
    /// <summary>The member of staff working on it.</summary>
    public Guid? OwnerUserId { get; set; }
    /// <summary>By when staff should have answered.</summary>
    public DateTimeOffset DueAtUtc { get; set; }
    public DateTimeOffset? FirstRespondedAtUtc { get; set; }
    public CaseOutcome? Outcome { get; set; }
    public string? Resolution { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class CaseMessage
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid AuthorUserId { get; set; }
    public CaseParty From { get; set; }
    public string Body { get; set; } = "";
    /// <summary>A note among staff, hidden from the person who opened the case.</summary>
    public bool Internal { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

internal sealed class SupportCaseConfiguration : IEntityTypeConfiguration<SupportCase>
{
    public void Configure(EntityTypeBuilder<SupportCase> builder)
    {
        builder.ToTable("Cases", "operations");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.OpenedAs).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Outcome).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Description).HasMaxLength(CaseRules.MaxDescriptionLength);
        builder.Property(c => c.Resolution).HasMaxLength(CaseRules.MaxResolutionLength);
        builder.Property(c => c.RowVersion).IsRowVersion();
        builder.HasIndex(c => new { c.Status, c.DueAtUtc });
        builder.HasIndex(c => new { c.OpenedByUserId, c.CreatedAtUtc });
        // One unresolved case per booking and person: a second report adds to the first instead.
        builder.HasIndex(c => new { c.BookingId, c.OpenedByUserId }).IsUnique().HasFilter("[Status] <> 'Resolved'")
            .HasDatabaseName("UX_Cases_OneOpenPerBookingAndPerson");
    }
}

internal sealed class CaseMessageConfiguration : IEntityTypeConfiguration<CaseMessage>
{
    public void Configure(EntityTypeBuilder<CaseMessage> builder)
    {
        builder.ToTable("CaseMessages", "operations");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.From).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Body).HasMaxLength(CaseRules.MaxMessageLength);
        builder.HasIndex(m => new { m.CaseId, m.CreatedAtUtc });
        builder.HasOne<SupportCase>().WithMany().HasForeignKey(m => m.CaseId).OnDelete(DeleteBehavior.Cascade);
    }
}
