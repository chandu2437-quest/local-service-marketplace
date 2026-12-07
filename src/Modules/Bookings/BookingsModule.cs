using Marketplace.Modules.Bookings.Configuration;
using Marketplace.Modules.Bookings.DataAccess;
using Marketplace.Modules.Bookings.Endpoints;
using Marketplace.Modules.Bookings.Managers;
using Marketplace.Modules.Bookings.Seeding;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.ModuleContracts;
using Marketplace.SharedKernel.Seeding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Bookings;

/// <summary>Composition root of the Bookings module: provider calendars, slots, holds and bookings.</summary>
public sealed class BookingsModule : IModule
{
    public string Name => "Bookings";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<BookingsOptions>(BookingsOptions.Section);
        services.AddSingleton<IValidateOptions<BookingsOptions>, BookingsOptionsValidator>();
        services.AddSingleton<IAddressProtector, AddressProtector>();
        services.AddScoped<IBookingStore, BookingStore>();
        services.AddScoped<Occupancy>();
        services.AddScoped<IScheduleManager, ScheduleManager>();
        services.AddScoped<IBookingManager, BookingManager>();
        services.AddScoped<IPaymentOutcomeHandler, BookingPaymentOutcomes>();
        services.AddScoped<IBookingDirectory, BookingDirectory>();
        services.AddScoped<IReportManager, ReportManager>();
        services.AddScoped<ISeedContributor, BookingsSeeder>();
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingsModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => BookingEndpoints.Map(endpoints);
}
