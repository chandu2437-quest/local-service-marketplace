using Marketplace.Modules.Identity.DataObjects;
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
    }
}
