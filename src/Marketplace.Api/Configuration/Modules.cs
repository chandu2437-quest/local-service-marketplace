using Marketplace.Modules.Bookings;
using Marketplace.Modules.Catalog;
using Marketplace.Modules.Discovery;
using Marketplace.Modules.Identity;
using Marketplace.Modules.Notifications;
using Marketplace.Modules.Operations;
using Marketplace.Modules.Payments;
using Marketplace.Modules.Pricing;
using Marketplace.Modules.Providers;
using Marketplace.Modules.Requests;
using Marketplace.Modules.Reviews;
using Marketplace.SharedKernel;

namespace Marketplace.Api.Configuration;

public static class Modules
{
    /// <summary>Every module of the monolith. Add new modules here and nowhere else.</summary>
    public static IReadOnlyList<IModule> All { get; } =
    [
        new IdentityModule(),
        new ProvidersModule(),
        new PricingModule(),
        new CatalogModule(),
        new DiscoveryModule(),
        new PaymentsModule(),
        new BookingsModule(),
        new RequestsModule(),
        new NotificationsModule(),
        new OperationsModule(),
        new ReviewsModule(),
    ];
}
