using System.Security.Cryptography;
using System.Text.Json;
using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.Configuration;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Bookings.DataAccess;

/// <summary>What is kept encrypted with a booking.</summary>
public sealed record PrivateBookingDetails(ServiceAddress Address, string? AccessInstructions);

/// <summary>Encrypts service addresses before they are stored and decrypts them for people allowed to see them.</summary>
public interface IAddressProtector
{
    byte[] Protect(PrivateBookingDetails details);
    PrivateBookingDetails Unprotect(byte[] stored);
}

/// <summary>AES-256-GCM with a fresh nonce per value. Layout: nonce (12) + tag (16) + ciphertext.</summary>
internal sealed class AddressProtector(IOptions<BookingsOptions> options) : IAddressProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly byte[] key = Convert.FromBase64String(options.Value.AddressEncryptionKey);

    public byte[] Protect(PrivateBookingDetails details)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(details, Json);
        var stored = new byte[NonceSize + TagSize + plain.Length];
        var nonce = stored.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, stored.AsSpan(NonceSize + TagSize), stored.AsSpan(NonceSize, TagSize));
        return stored;
    }

    public PrivateBookingDetails Unprotect(byte[] stored)
    {
        var plain = new byte[stored.Length - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(stored.AsSpan(0, NonceSize), stored.AsSpan(NonceSize + TagSize), stored.AsSpan(NonceSize, TagSize), plain);
        return JsonSerializer.Deserialize<PrivateBookingDetails>(plain, Json)!;
    }
}
