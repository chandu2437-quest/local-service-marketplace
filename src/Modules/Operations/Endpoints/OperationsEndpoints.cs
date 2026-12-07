using Marketplace.Modules.Operations.BusinessObjects;
using Marketplace.Modules.Operations.Contracts;
using Marketplace.Modules.Operations.Managers;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Operations.Endpoints;

internal static class OperationsEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // ---- The person who reports a problem ----------------------------------------------
        var cases = endpoints.MapGroup("/cases").WithTags("Support cases").RequireAuthorization();

        cases.MapPost("", async Task<Created<CaseResponse>> (OpenCaseRequest body, ICaseManager manager, CancellationToken ct) =>
            {
                var opened = await manager.OpenAsync(new NewCase(body.BookingId, body.Kind, body.Description), ct);
                return TypedResults.Created($"/v1/cases/{opened.Id}", ToResponse(opened));
            })
            .WithName("OpenCase")
            .WithSummary("Reports a problem with a booking, by its consumer or a member of its provider. 409 case.already_open while an earlier report is unresolved.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        cases.MapGet("", async Task<Ok<CaseResponse[]>> (ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListMineAsync(ct)).Select(ToResponse).ToArray()))
            .WithName("ListMyCases");

        cases.MapGet("/{caseId:guid}", async Task<Ok<CaseResponse>> (Guid caseId, ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetMineAsync(caseId, ct))))
            .WithName("GetMyCase").ProducesProblem(StatusCodes.Status404NotFound);

        cases.MapPost("/{caseId:guid}/messages", async Task<Ok<CaseResponse>> (Guid caseId, CaseMessageRequest body, ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.AddMessageAsync(caseId, body.Body, ct))))
            .WithName("AddCaseMessage")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // ---- Platform staff -----------------------------------------------------------------
        var admin = endpoints.MapGroup("/admin").WithTags("Admin").RequireAuthorization(Policies.PlatformStaff);

        admin.MapGet("/cases", async Task<Ok<CaseResponse[]>> (
                CaseStatus? status, bool? openOnly, bool? mineOnly, bool? overdueOnly, Guid? bookingId, int? limit, ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListForStaffAsync(
                    new StaffCaseQuery(status, openOnly ?? false, mineOnly ?? false, overdueOnly ?? false, bookingId, limit), ct)).Select(ToResponse).ToArray()))
            .WithName("AdminListCases").WithSummary("Support cases, the ones waiting longest for an answer first.")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapGet("/cases/{caseId:guid}", async Task<Ok<CaseResponse>> (Guid caseId, ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetForStaffAsync(caseId, ct))))
            .WithName("AdminGetCase").ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/cases/{caseId:guid}/take", async Task<Ok<CaseResponse>> (Guid caseId, ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.TakeAsync(caseId, ct))))
            .WithName("AdminTakeCase").WithSummary("Makes the caller the member of staff working on the case.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapPost("/cases/{caseId:guid}/messages", async Task<Ok<CaseResponse>> (
                Guid caseId, StaffCaseMessageRequest body, ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.AddStaffMessageAsync(caseId, body.Body, body.Internal, ct))))
            .WithName("AdminAddCaseMessage").WithSummary("A reply the opener reads and is emailed about, or an internal note among staff.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapPost("/cases/{caseId:guid}/resolve", async Task<Ok<CaseResponse>> (
                Guid caseId, ResolveCaseRequest body, ICaseManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.ResolveAsync(caseId, body.Outcome, body.Resolution, ct))))
            .WithName("AdminResolveCase").WithSummary("Closes a case with its outcome and what was decided, for the opener to read.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapGet("/audit", async Task<Ok<AuditEntryResponse[]>> (
                string? entityType, string? entityId, string? action, Guid? actorUserId, long? beforeId, int? limit, IPlatformManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListAuditAsync(new AuditQuery(entityType, entityId, action, actorUserId, beforeId, limit ?? 50), ct))
                    .Select(line => new AuditEntryResponse(line.Entry.Id, line.Entry.OccurredAtUtc, line.Entry.ActorUserId, line.ActorName, line.Entry.ActorKind,
                        line.Entry.Action, line.Entry.EntityType, line.Entry.EntityId, line.Entry.Reason, line.Entry.DataJson)).ToArray()))
            .WithName("AdminListAudit")
            .WithSummary("The audit log, newest first. 'action' is exact, or a prefix when it ends in a dot (\"booking.\"). Page with 'beforeId'.")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapGet("/outbox/dead-letters", async Task<Ok<DeadLetterResponse[]>> (IPlatformManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListDeadLettersAsync(ct))
                    .Select(d => new DeadLetterResponse(d.Id, d.Type, d.OccurredAtUtc, d.SetAsideAtUtc, d.Attempts, d.LastError)).ToArray()))
            .WithName("AdminListDeadLetters").WithSummary("Events (notifications and follow-up work) that failed too often and were set aside.");

        admin.MapPost("/outbox/dead-letters/{eventId:guid}/retry", async Task<NoContent> (Guid eventId, IPlatformManager manager, CancellationToken ct) =>
            {
                await manager.RetryDeadLetterAsync(eventId, ct);
                return TypedResults.NoContent();
            })
            .WithName("AdminRetryDeadLetter").RequireAuthorization(Policies.PlatformAdmin).ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapGet("/feature-flags", Ok<FeatureFlagResponse[]> (IPlatformManager manager) =>
                TypedResults.Ok(manager.ListFeatureFlags().Select(f => new FeatureFlagResponse(f.Name, f.Enabled)).ToArray()))
            .WithName("AdminListFeatureFlags").WithSummary("The feature flags of this environment. They are set in configuration, not here.");
    }

    private static CaseResponse ToResponse(CaseView c) => new(
        c.Id, c.Reference, c.Kind, c.Status, c.OpenedAs, c.BookingId, c.BookingReference, c.ServiceName, c.ProviderName, c.ProviderId, c.Description,
        c.OpenedByUserId, c.OpenedByName, c.OpenedByEmail, c.OwnerUserId, c.OwnerName, c.CreatedAtUtc, c.DueAtUtc, c.FirstRespondedAtUtc, c.Overdue,
        c.Outcome, c.Resolution, c.ResolvedAtUtc,
        [.. c.Messages.Select(m => new CaseMessageResponse(m.Id, m.From, m.AuthorName, m.Body, m.Internal, m.CreatedAtUtc))]);
}
