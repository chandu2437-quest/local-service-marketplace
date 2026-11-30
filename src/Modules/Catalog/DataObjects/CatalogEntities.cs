using Marketplace.Modules.Catalog.BusinessObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Marketplace.Modules.Catalog.DataObjects;

public sealed class PricingModel
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>True when a price cannot be computed up front and the provider must quote.</summary>
    public bool RequiresQuote { get; set; }
    public int SortOrder { get; set; }
}

public sealed class Category
{
    public Guid Id { get; set; }
    public Guid? ParentId { get; set; }
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public CategoryStatus Status { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Alternative search terms, for example "maid" for cleaning.</summary>
    public List<string> Synonyms { get; set; } = [];
    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>An immutable, versioned definition of a category's inputs and pricing model.</summary>
public sealed class ServiceSchema
{
    public Guid Id { get; set; }
    public Guid CategoryId { get; set; }
    public int Version { get; set; }
    public string PricingModelKey { get; set; } = "";
    public string InputSchemaJson { get; set; } = "";
    public DateTimeOffset PublishedAtUtc { get; set; }
    public Guid? PublishedByUserId { get; set; }
}

internal sealed class PricingModelConfiguration : IEntityTypeConfiguration<PricingModel>
{
    public void Configure(EntityTypeBuilder<PricingModel> builder)
    {
        builder.ToTable("PricingModels", "catalog");
        builder.HasKey(m => m.Key);
        builder.Property(m => m.Key).HasMaxLength(40);
        builder.Property(m => m.Name).HasMaxLength(100);
        builder.Property(m => m.Description).HasMaxLength(500);
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories", "catalog");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Slug).HasMaxLength(SharedKernel.Slug.MaxLength);
        builder.Property(c => c.Name).HasMaxLength(100);
        builder.Property(c => c.Description).HasMaxLength(500);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(c => c.Slug).IsUnique();
        builder.HasIndex(c => new { c.Status, c.SortOrder });
        builder.HasOne<Category>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServiceSchemaConfiguration : IEntityTypeConfiguration<ServiceSchema>
{
    public void Configure(EntityTypeBuilder<ServiceSchema> builder)
    {
        builder.ToTable("ServiceSchemas", "catalog");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.PricingModelKey).HasMaxLength(40);
        builder.HasIndex(s => new { s.CategoryId, s.Version }).IsUnique();
        builder.HasOne<Category>().WithMany().HasForeignKey(s => s.CategoryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PricingModel>().WithMany().HasForeignKey(s => s.PricingModelKey).OnDelete(DeleteBehavior.Restrict);
    }
}
