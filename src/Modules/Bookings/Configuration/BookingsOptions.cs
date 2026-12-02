using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Bookings.Configuration;

public sealed class BookingsOptions
{
    public const string Section = "Bookings";

    /// <summary>How long a chosen time is reserved while the consumer pays.</summary>
    [Range(1, 120)]
    public int HoldMinutes { get; set; }

    /// <summary>Spacing of the start times offered to consumers.</summary>
    [Range(5, 240)]
    public int SlotIntervalMinutes { get; set; }

    /// <summary>Earliest start, counted from now, so providers are never booked at no notice.</summary>
    [Range(0, 7 * 24 * 60)]
    public int MinLeadMinutes { get; set; }

    /// <summary>How far ahead a time can be booked.</summary>
    [Range(1, 365)]
    public int MaxAdvanceDays { get; set; }

    /// <summary>Gap kept between two jobs of a provider until they set their own.</summary>
    [Range(0, 240)]
    public int DefaultTravelBufferMinutes { get; set; }

    /// <summary>A consumer who cancels at least this long before the start gets a full refund.</summary>
    [Range(0, 30 * 24)]
    public int FreeCancellationHours { get; set; }

    /// <summary>Base64 of the 32-byte key that encrypts service addresses at rest.</summary>
    [Required, SuppliedAtDeploy]
    public string AddressEncryptionKey { get; set; } = "";
}

internal sealed class BookingsOptionsValidator : IValidateOptions<BookingsOptions>
{
    public ValidateOptionsResult Validate(string? name, BookingsOptions options)
    {
        if (options.AddressEncryptionKey.Length == 0) return ValidateOptionsResult.Success; // reported as missing elsewhere
        var buffer = new byte[64];
        return Convert.TryFromBase64String(options.AddressEncryptionKey, buffer, out var written) && written == 32
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Bookings:AddressEncryptionKey must be the base64 encoding of exactly 32 bytes.");
    }
}
