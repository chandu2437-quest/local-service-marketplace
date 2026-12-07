using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.Contracts;
using Marketplace.Modules.Bookings.Managers;
using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Bookings.Endpoints;

internal static class BookingEndpoints
{
    public const string IdempotencyHeader = "Idempotency-Key";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // ---- Public: when can this service be done? ---------------------------------------
        endpoints.MapGet("/services/{serviceId:guid}/slots", async Task<Ok<ServiceAvailabilityResponse>> (
                Guid serviceId, DateOnly? from, int? days, Guid? quoteId, IBookingManager manager, CancellationToken ct) =>
            {
                var a = await manager.GetAvailabilityAsync(serviceId, from, days, quoteId, ct);
                return TypedResults.Ok(new ServiceAvailabilityResponse(a.Bookable, a.NotBookableReason, a.TimeZoneId, a.DurationMinutes,
                    [.. a.Days.Select(d => new SlotDayResponse(d.Date, [.. d.Slots.Select(s => new SlotResponse(s.StartUtc, s.EndUtc, s.LocalTime))]))]));
            })
            .WithName("GetServiceSlots").WithTags("Bookings")
            .WithSummary("Start times a consumer can choose, by local day of the provider. 'from' defaults to today; up to 14 days. Pass the quoteId of an accepted offer to get times for the job length agreed in it.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ---- Consumer ----------------------------------------------------------------------
        var consumer = endpoints.MapGroup("").WithTags("Bookings").RequireAuthorization();

        consumer.MapPost("/holds", async Task<Created<HoldResponse>> (CreateHoldRequest request, IBookingManager manager, CancellationToken ct) =>
            {
                var hold = await manager.CreateHoldAsync(request.QuoteId, request.StartUtc, ct);
                return TypedResults.Created($"/v1/holds/{hold.Id}", new HoldResponse(hold.Id, hold.QuoteId, hold.StartUtc, hold.EndUtc, hold.ExpiresAtUtc, hold.Status));
            })
            .WithName("CreateHold").WithSummary("Reserves a time for a quote for a few minutes. 409 booking.slot_unavailable when it is taken.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        consumer.MapDelete("/holds/{holdId:guid}", async Task<NoContent> (Guid holdId, IBookingManager manager, CancellationToken ct) =>
            {
                await manager.ReleaseHoldAsync(holdId, ct);
                return TypedResults.NoContent();
            })
            .WithName("ReleaseHold").ProducesProblem(StatusCodes.Status404NotFound);

        consumer.MapPost("/bookings", async Task<Created<BookingResponse>> (
                CreateBookingRequest request, [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey, IBookingManager manager, CancellationToken ct) =>
            {
                var address = request.Address is { } a ? new ServiceAddress(a.Line1, a.Line2, a.City, a.Region, a.PostalCode) : null;
                var booking = await manager.CreateAsync(new NewBooking(request.HoldId, address, request.AccessInstructions, idempotencyKey), ct);
                return TypedResults.Created($"/v1/bookings/{booking.Id}", ToResponse(booking));
            })
            .WithName("CreateBooking")
            .WithSummary("Turns a hold into a booking awaiting payment. Requires an Idempotency-Key header; a retry returns the same booking.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        consumer.MapGet("/bookings", async Task<Ok<IReadOnlyList<BookingResponse>>> (IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok<IReadOnlyList<BookingResponse>>([.. (await manager.ListMineAsync(ct)).Select(ToResponse)]))
            .WithName("ListMyBookings");

        consumer.MapGet("/bookings/{bookingId:guid}", async Task<Ok<BookingResponse>> (Guid bookingId, IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetAsync(bookingId, ct))))
            .WithName("GetBooking").WithSummary("For the consumer, the provider's members and platform staff.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        consumer.MapPost("/bookings/{bookingId:guid}/cancel", async Task<Ok<BookingResponse>> (
                Guid bookingId, CancelBookingRequest request, IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.CancelAsync(bookingId, request.Reason, ct))))
            .WithName("CancelBooking")
            .WithSummary("By the consumer, the provider (reason required) or an admin. Refunds follow the cancellation policy.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // ---- Provider portal ---------------------------------------------------------------
        var portal = endpoints.MapGroup("/provider").WithTags("Provider portal").RequireAuthorization();

        portal.MapGet("/organizations/{providerId:guid}/bookings", async Task<Ok<IReadOnlyList<BookingResponse>>> (
                Guid providerId, DateTimeOffset? from, DateTimeOffset? to, IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok<IReadOnlyList<BookingResponse>>([.. (await manager.ListForProviderAsync(providerId, from, to, ct)).Select(ToResponse)]))
            .WithName("ListProviderBookings").ProducesProblem(StatusCodes.Status403Forbidden);

        portal.MapPost("/bookings/{bookingId:guid}/start", async Task<Ok<BookingResponse>> (Guid bookingId, IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.StartAsync(bookingId, ct))))
            .WithName("StartBooking").ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        portal.MapPost("/bookings/{bookingId:guid}/complete", async Task<Ok<BookingResponse>> (Guid bookingId, IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.CompleteAsync(bookingId, ct))))
            .WithName("CompleteBooking").ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        portal.MapGet("/organizations/{providerId:guid}/calendar", async Task<Ok<ProviderCalendarResponse>> (
                Guid providerId, IScheduleManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetAsync(providerId, ct))))
            .WithName("GetProviderCalendar").ProducesProblem(StatusCodes.Status403Forbidden);

        portal.MapPut("/organizations/{providerId:guid}/calendar", async Task<Ok<ProviderCalendarResponse>> (
                Guid providerId, SaveHoursRequest request, IScheduleManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.SaveHoursAsync(providerId, request.TravelBufferMinutes,
                    request.Windows is null ? null : [.. request.Windows.Select(w => new WorkingWindow(w.Day, w.StartMinute, w.EndMinute))], ct))))
            .WithName("SaveProviderHours").WithSummary("Replaces the week's working hours and the travel gap between jobs.")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapPost("/organizations/{providerId:guid}/calendar/time-off", async Task<Created<TimeOffResponse>> (
                Guid providerId, AddTimeOffRequest request, IScheduleManager manager, CancellationToken ct) =>
            {
                var block = await manager.AddTimeOffAsync(providerId, request.StartUtc, request.EndUtc, request.Reason, ct);
                return TypedResults.Created((string?)null, new TimeOffResponse(block.Id, block.StartUtc, block.EndUtc, block.Reason));
            })
            .WithName("AddProviderTimeOff").ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        portal.MapDelete("/time-off/{timeOffId:guid}", async Task<NoContent> (Guid timeOffId, IScheduleManager manager, CancellationToken ct) =>
            {
                await manager.RemoveTimeOffAsync(timeOffId, ct);
                return TypedResults.NoContent();
            })
            .WithName("RemoveProviderTimeOff").ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);

        portal.MapGet("/organizations/{providerId:guid}/summary", async Task<Ok<ProviderDashboardResponse>> (Guid providerId, IReportManager manager, CancellationToken ct) =>
            {
                var s = await manager.GetProviderSummaryAsync(providerId, ct);
                return TypedResults.Ok(new ProviderDashboardResponse(s.ProviderId, s.TimeZoneId, s.Currency, s.JobsToday, s.NextJobUtc, s.CompletedThisMonth,
                    s.EarnedThisMonth, s.CommissionThisMonth, s.PricesSaved, s.Booked, s.Completed, s.Cancelled));
            })
            .WithName("GetProviderSummary").WithSummary("Today's jobs, this month's earnings and the last 30 days, for the provider's dashboard.")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet("/admin/reports/revenue", async Task<Ok<RevenueReportResponse>> (int? months, IReportManager manager, CancellationToken ct) =>
            {
                var report = await manager.GetRevenueAsync(months, ct);
                return TypedResults.Ok(new RevenueReportResponse(report.Currency, [.. report.Months.Select(m =>
                    new RevenueMonthResponse(m.Month, m.Charged, m.Refunded, m.CompletedJobs, m.Commission, m.ProviderShare, m.CancelledBookings))], report.CompletedJobsEver));
            })
            .WithName("AdminGetRevenueReport").WithTags("Admin").RequireAuthorization(Policies.PlatformStaff)
            .WithSummary("Money and jobs by calendar month (UTC), newest first: 6 months unless 'months' says otherwise (up to 24).");

        // ---- Platform staff ----------------------------------------------------------------
        var admin = endpoints.MapGroup("/admin/bookings").WithTags("Admin");

        admin.MapGet("", async Task<Ok<IReadOnlyList<StaffBookingResponse>>> (
                BookingStatus? status, BookingAttention? attention, bool? attentionOnly, Guid? providerId, string? search, int? limit,
                IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok<IReadOnlyList<StaffBookingResponse>>([.. (await manager.ListForStaffAsync(
                    new StaffBookingQuery(status, attention, attentionOnly ?? false, providerId, search, limit), ct)).Select(ToResponse)]))
            .WithName("AdminListBookings").RequireAuthorization(Policies.PlatformStaff)
            .WithSummary("Bookings of every provider, newest first. 'attentionOnly' keeps those staff should look at; 'search' takes a reference (BK-...) or an id.")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapGet("/{bookingId:guid}", async Task<Ok<StaffBookingResponse>> (Guid bookingId, IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetForStaffAsync(bookingId, ct))))
            .WithName("AdminGetBooking").RequireAuthorization(Policies.PlatformStaff).ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/{bookingId:guid}/complete", async Task<Ok<StaffBookingResponse>> (
                Guid bookingId, CompleteBookingAsStaffRequest request, IBookingManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.CompleteAsStaffAsync(bookingId, request.Reason, ct))))
            .WithName("AdminCompleteBooking").RequireAuthorization(Policies.PlatformAdmin)
            .WithSummary("Closes a job the provider left open as done. The reason is recorded in the audit log.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static StaffBookingResponse ToResponse(StaffBookingView view) =>
        new(ToResponse(view.Booking), view.Attention, view.ConsumerName, view.ConsumerEmail);

    private static ProviderCalendarResponse ToResponse(ProviderCalendar calendar) =>
        new(calendar.TravelBufferMinutes, [.. calendar.Windows.Select(w => new WorkingWindowDto(w.Day, w.StartMinute, w.EndMinute))],
            [.. calendar.TimeOff.Select(t => new TimeOffResponse(t.Id, t.StartUtc, t.EndUtc, t.Reason))]);

    private static BookingResponse ToResponse(BookingView b) =>
        new(b.Id, b.Reference, b.Status, b.QuoteId, b.ServiceId, b.ProviderId, b.ServiceName, b.ProviderName, b.TimeZoneId,
            b.StartUtc, b.EndUtc, b.DurationMinutes, b.Total, b.Currency, b.CreatedAtUtc, b.PaymentDueAtUtc,
            b.Address is { } a ? new AddressDto(a.Line1, a.Line2, a.City, a.Region, a.PostalCode) : null,
            b.AccessInstructions, b.CancellationReason, b.CanCancel, b.CancelRefunds, b.PaymentStatus, b.RefundedAmount);
}
