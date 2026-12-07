using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Contracts;
using Marketplace.Modules.Payments.Managers;
using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Payments.Endpoints;

/// <summary>What platform staff do with money: look at a booking's payment, refund, reconcile.</summary>
internal static class PaymentAdminEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/admin").WithTags("Admin");

        admin.MapGet("/bookings/{bookingId:guid}/payment", async Task<Ok<PaymentDetailsResponse>> (Guid bookingId, IRefundManager manager, CancellationToken ct) =>
            {
                var d = await manager.GetPaymentDetailsAsync(bookingId, ct);
                return TypedResults.Ok(new PaymentDetailsResponse(d.Payment.Id, d.Payment.Status, d.Payment.Amount, d.Payment.RefundedAmount, d.Payment.Currency,
                    d.Payment.Processor, d.Refundable, d.ApprovalThreshold,
                    [.. d.Ledger.Select(l => new LedgerLineResponse(l.Id, l.Type, l.Amount, l.Currency, l.ProcessorReference, l.OccurredAtUtc))],
                    [.. d.Refunds.Select(ToResponse)]));
            })
            .WithName("AdminGetBookingPayment").RequireAuthorization(Policies.PlatformStaff)
            .WithSummary("The payment of a booking with its ledger lines and refunds.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/bookings/{bookingId:guid}/refunds", async Task<Ok<RefundResponse>> (
                Guid bookingId, RefundRequestBody body, IRefundManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.RequestAsync(bookingId, body.Amount, body.Reason, body.CaseId, ct))))
            .WithName("AdminRefundBooking").RequireAuthorization(Policies.PlatformAdmin)
            .WithSummary("Refunds part or all of a paid booking. At or above the approval threshold the refund waits (PendingApproval) for a second admin.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).ProducesProblem(StatusCodes.Status502BadGateway);

        admin.MapGet("/refunds", async Task<Ok<RefundResponse[]>> (RefundRequestStatus? status, int? limit, IRefundManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListAsync(status, limit, ct)).Select(ToResponse).ToArray()))
            .WithName("AdminListRefunds").RequireAuthorization(Policies.PlatformStaff)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapPost("/refunds/{refundId:guid}/approve", async Task<Ok<RefundResponse>> (Guid refundId, IRefundManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.ApproveAsync(refundId, ct))))
            .WithName("AdminApproveRefund").RequireAuthorization(Policies.PlatformAdmin)
            .WithSummary("Approves a waiting refund and returns the money. 409 payment.refund_needs_another_admin for the admin who asked for it.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status502BadGateway);

        admin.MapPost("/refunds/{refundId:guid}/reject", async Task<Ok<RefundResponse>> (
                Guid refundId, RejectRefundBody body, IRefundManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.RejectAsync(refundId, body.Reason, ct))))
            .WithName("AdminRejectRefund").RequireAuthorization(Policies.PlatformAdmin)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapGet("/reconciliation", async Task<Ok<ReconciliationResponse>> (IReconciliationManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.GetOverviewAsync(ct))))
            .WithName("AdminGetReconciliation").RequireAuthorization(Policies.PlatformStaff)
            .WithSummary("The latest reconciliation run with what it found, and the runs before it.");

        admin.MapPost("/reconciliation/runs", async Task<Ok<ReconciliationResponse>> (IReconciliationManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.RunAsync(ct))))
            .WithName("AdminRunReconciliation").RequireAuthorization(Policies.PlatformAdmin)
            .WithSummary("Checks recent payments against the ledger, their bookings and the processor now.");
    }

    private static RefundResponse ToResponse(RefundRequestInfo r) => new(
        r.Id, r.BookingId, r.BookingReference, r.Amount, r.Currency, r.Reason, r.CaseId, r.Status, r.RequestedByUserId, r.RequestedByName,
        r.RequestedAtUtc, r.DecidedByUserId, r.DecidedByName, r.DecidedAtUtc, r.DecisionReason);

    private static ReconciliationResponse ToResponse(ReconciliationOverview o) => new(
        o.Latest is null ? null : ToResponse(o.Latest),
        [.. o.Findings.Select(f => new ReconciliationFindingResponse(f.Id, f.PaymentId, f.BookingId, f.BookingReference, f.Kind, f.Detail))],
        [.. o.RecentRuns.Select(ToResponse)]);

    private static ReconciliationRunResponse ToResponse(ReconciliationRunInfo r) => new(
        r.Id, r.StartedAtUtc, r.FinishedAtUtc, r.Trigger, r.PaymentsChecked, r.ProcessorChecked, r.ProcessorUnavailable, r.Truncated,
        r.FindingCount, r.ChargedTotal, r.RefundedTotal, r.Currency);
}
