using Marketplace.Modules.Notifications.Configuration;
using Marketplace.Modules.Notifications.DataAccess;
using Marketplace.Modules.Notifications.Managers;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Messaging;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Modules.Notifications;

/// <summary>Composition root of the Notifications module: emails about requests, offers and bookings, sent from outbox events.</summary>
public sealed class NotificationsModule : IModule
{
    public string Name => "Notifications";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<NotificationsOptions>(NotificationsOptions.Section);
        services.AddScoped<INotificationStore, NotificationStore>();
        services.AddScoped<IOutboxHandler, NotificationHandler>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        // No endpoints: this module only reacts to events.
    }
}
