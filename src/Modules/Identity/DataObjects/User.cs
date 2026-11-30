using Marketplace.SharedKernel.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Identity.DataObjects;

/// <summary>A person known to the platform. Credentials live with the identity provider.</summary>
public sealed class User
{
    public Guid Id { get; set; }
    /// <summary>The <c>sub</c> claim of the identity provider.</summary>
    public string IdentitySubject { get; set; } = "";
    /// <summary>Lower-cased.</summary>
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public PlatformRole PlatformRole { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", "identity");
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.IdentitySubject).HasMaxLength(200);
        builder.Property(u => u.Email).HasMaxLength(320);
        builder.Property(u => u.DisplayName).HasMaxLength(200);
        builder.Property(u => u.PlatformRole).HasConversion<string>().HasMaxLength(20);
        builder.Property(u => u.RowVersion).IsRowVersion();
        builder.HasIndex(u => u.IdentitySubject).IsUnique();
        builder.HasIndex(u => u.Email).IsUnique();
    }
}
