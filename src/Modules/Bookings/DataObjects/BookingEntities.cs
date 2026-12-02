using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Bookings.DataObjects;

/// <summary>Calendar settings of a provider. One capacity resource per provider in the pilot.</summary>
public sealed class ProviderSchedule : ITenantScoped
{
    public Guid ProviderId { get; set; }
    /// <summary>Gap kept between two jobs, for travel.</summary>
    public int TravelBufferMinutes { get; set; }
}

/// <summary>Working hours on one weekday, in the provider's local time.</summary>
public sealed class AvailabilityWindow : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public DayOfWeek Day { get; set; }
    public int StartMinute { get; set; }
    public int EndMinute { get; set; }
}

/// <summary>Time a provider is not available (an exception to the working hours).</summary>
public sealed class TimeBlock : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public string? Reason { get; set; }
}

/// <summary>
/// A time reserved for a consumer for a few minutes while they pay. Created by consumers
/// about a provider, so (like quotes and bookings) it is a marketplace record, not a tenant row.
/// </summary>
public sealed class Hold
{
    public Guid Id { get; set; }
    public Guid QuoteId { get; set; }
    public Guid ProviderId { get; set; }
    public Guid ServiceId { get; set; }
    public Guid ConsumerUserId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public HoldStatus Status { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class Booking
{
    public Guid Id { get; set; }
    public Guid QuoteId { get; set; }
    public Guid HoldId { get; set; }
    public Guid ServiceId { get; set; }
    public Guid ProviderId { get; set; }
    public Guid ConsumerUserId { get; set; }

    // Copied from the quote, so the booking reads the same whatever changes later.
    public string ServiceName { get; set; } = "";
    public string ProviderName { get; set; } = "";
    public string TimeZoneId { get; set; } = "";
    public int DurationMinutes { get; set; }
    public long Total { get; set; }
    public string Currency { get; set; } = "";
    /// <summary>The marketplace commission rule in force when the booking was made.</summary>
    public int CommissionBasisPoints { get; set; }

    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public BookingStatus Status { get; set; }
    /// <summary>Until when an unpaid booking keeps its time.</summary>
    public DateTimeOffset PaymentDueAtUtc { get; set; }

    /// <summary>The service address and access instructions, encrypted. Never queried.</summary>
    public byte[] PrivateDetails { get; set; } = [];
    /// <summary>Postal code only, for coarse reporting without decrypting.</summary>
    public string PostalCode { get; set; } = "";

    public string? CancellationReason { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>Remembers what a retried request already created, per person and action.</summary>
public sealed class IdempotencyRecord
{
    public Guid UserId { get; set; }
    public string Action { get; set; } = "";
    public string Key { get; set; } = "";
    public Guid ResourceId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

internal sealed class ProviderScheduleConfiguration : IEntityTypeConfiguration<ProviderSchedule>
{
    public void Configure(EntityTypeBuilder<ProviderSchedule> builder)
    {
        builder.ToTable("ProviderSchedules", "bookings");
        builder.HasKey(s => s.ProviderId);
        builder.Property(s => s.ProviderId).ValueGeneratedNever();
    }
}

internal sealed class AvailabilityWindowConfiguration : IEntityTypeConfiguration<AvailabilityWindow>
{
    public void Configure(EntityTypeBuilder<AvailabilityWindow> builder)
    {
        builder.ToTable("AvailabilityWindows", "bookings");
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.HasIndex(w => new { w.ProviderId, w.Day });
    }
}

internal sealed class TimeBlockConfiguration : IEntityTypeConfiguration<TimeBlock>
{
    public void Configure(EntityTypeBuilder<TimeBlock> builder)
    {
        builder.ToTable("TimeBlocks", "bookings");
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Reason).HasMaxLength(200);
        builder.HasIndex(b => new { b.ProviderId, b.EndUtc });
    }
}

internal sealed class HoldConfiguration : IEntityTypeConfiguration<Hold>
{
    public void Configure(EntityTypeBuilder<Hold> builder)
    {
        builder.ToTable("Holds", "bookings");
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(h => new { h.ProviderId, h.Status, h.EndUtc });
        builder.HasIndex(h => new { h.ConsumerUserId, h.QuoteId });
    }
}

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("Bookings", "bookings");
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.ServiceName).HasMaxLength(100);
        builder.Property(b => b.ProviderName).HasMaxLength(120);
        builder.Property(b => b.TimeZoneId).HasMaxLength(64);
        builder.Property(b => b.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.PostalCode).HasMaxLength(20);
        builder.Property(b => b.CancellationReason).HasMaxLength(BookingRules.MaxReasonLength);
        builder.Property(b => b.RowVersion).IsRowVersion();
        builder.HasIndex(b => new { b.ProviderId, b.StartUtc });
        builder.HasIndex(b => new { b.ConsumerUserId, b.StartUtc });
        builder.HasIndex(b => b.HoldId).IsUnique();
    }
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords", "bookings");
        builder.HasKey(r => new { r.UserId, r.Action, r.Key });
        builder.Property(r => r.Action).HasMaxLength(60);
        builder.Property(r => r.Key).HasMaxLength(BookingRules.MaxIdempotencyKeyLength);
    }
}
