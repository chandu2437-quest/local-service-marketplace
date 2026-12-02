using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.Modules.Payments.DataObjects;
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

        // Bookings, holds and payments keep pointing at what they are about.
        modelBuilder.Entity<Hold>(hold =>
        {
            hold.HasOne<Quote>().WithMany().HasForeignKey(h => h.QuoteId).OnDelete(DeleteBehavior.Restrict);
            hold.HasOne<Provider>().WithMany().HasForeignKey(h => h.ProviderId).OnDelete(DeleteBehavior.Restrict);
            hold.HasOne<User>().WithMany().HasForeignKey(h => h.ConsumerUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Booking>(booking =>
        {
            booking.HasOne<Quote>().WithMany().HasForeignKey(b => b.QuoteId).OnDelete(DeleteBehavior.Restrict);
            booking.HasOne<Hold>().WithMany().HasForeignKey(b => b.HoldId).OnDelete(DeleteBehavior.Restrict);
            booking.HasOne<Service>().WithMany().HasForeignKey(b => b.ServiceId).OnDelete(DeleteBehavior.Restrict);
            booking.HasOne<Provider>().WithMany().HasForeignKey(b => b.ProviderId).OnDelete(DeleteBehavior.Restrict);
            booking.HasOne<User>().WithMany().HasForeignKey(b => b.ConsumerUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Payment>().HasOne<Booking>().WithMany().HasForeignKey(p => p.BookingId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PayoutAccount>().HasOne<Provider>().WithMany().HasForeignKey(a => a.ProviderId).OnDelete(DeleteBehavior.Cascade);
        foreach (var tenantRow in new[] { typeof(ProviderSchedule), typeof(AvailabilityWindow), typeof(TimeBlock) })
            modelBuilder.Entity(tenantRow).HasOne(typeof(Provider)).WithMany().HasForeignKey(nameof(Hold.ProviderId)).OnDelete(DeleteBehavior.Cascade);
    }
}
