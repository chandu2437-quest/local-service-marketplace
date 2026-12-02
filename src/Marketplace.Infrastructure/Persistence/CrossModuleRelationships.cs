using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.Modules.Pricing.DataObjects;
using Marketplace.Modules.Providers.DataObjects;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Infrastructure.Persistence;

/// <summary>
/// Foreign keys that cross module boundaries. Modules do not reference each other's data
/// objects, so these relationships are declared here, in one place.
/// </summary>
internal static class CrossModuleRelationships
{
    public static void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Membership>()
            .HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);

        // A quote keeps pointing at what it priced; none of these may be deleted from under it.
        modelBuilder.Entity<Quote>(quote =>
        {
            quote.HasOne<Service>().WithMany().HasForeignKey(q => q.ServiceId).OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<ServicePriceVersion>().WithMany().HasForeignKey(q => q.PriceVersionId).OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<Provider>().WithMany().HasForeignKey(q => q.ProviderId).OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<Category>().WithMany().HasForeignKey(q => q.CategoryId).OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<User>().WithMany().HasForeignKey(q => q.ConsumerUserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
