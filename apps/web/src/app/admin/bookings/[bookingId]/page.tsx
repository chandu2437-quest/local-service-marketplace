import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { first } from "@/business-objects/discovery";
import { formatMoney, toInt } from "@/business-objects/money";
import {
  attentionLabel,
  auditActionLabel,
  caseKindLabel,
  caseStatusLabel,
  caseStatusTone,
  formatDateTime,
  refundStatusLabel,
  refundStatusTone,
} from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { CompleteBookingForm, RefundDecisionForm, RefundForm } from "@/components/admin/operations-forms";
import { AdminTable, NoAdminAccess, adminLink } from "@/components/admin/shared";
import { BookingFacts, BookingStatusBadge } from "@/components/booking/booking-summary";
import { CancelBookingForm } from "@/components/booking/forms";
import { BackLink, noticeText } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { getBookingForStaff, getBookingPayment, listAudit, listCasesForStaff } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Booking (admin)" };

const notices = {
  refunded: "Refund issued. The customer is told by email.",
  "refund-waiting": "Refund recorded. It is waiting for a second admin to approve it; nothing has been refunded yet.",
  "refund-approved": "Refund approved and issued. The customer is told by email.",
  "refund-rejected": "Refund rejected. Nothing was refunded.",
  completed: "The booking is marked as completed.",
  cancelled: "The booking was cancelled and the customer refunded in full.",
};

export default function AdminBookingPage(props: PageProps<"/admin/bookings/[bookingId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the booking" />}>
      <AdminBooking {...props} />
    </Suspense>
  );
}

async function AdminBooking({ params, searchParams }: PageProps<"/admin/bookings/[bookingId]">) {
  const [{ bookingId }, query] = await Promise.all([params, searchParams]);
  const caseId = first(query.case) || undefined;
  const here = `/admin/bookings/${bookingId}${caseId ? `?case=${caseId}` : ""}`;
  const user = await requireUser(here);
  if (!isPlatformStaff(user))
    return (
      <Page title="Booking">
        <NoAdminAccess />
      </Page>
    );
  const staffBooking = await loadOrNoAccess(() => getBookingForStaff(bookingId, here));
  if (!staffBooking)
    return (
      <Page title="Booking">
        <NoAdminAccess />
      </Page>
    );
  const [payment, cases, trail] = await Promise.all([
    getBookingPayment(bookingId, here),
    listCasesForStaff(here, { bookingId }),
    listAudit(here, { entityType: "Booking", entityId: bookingId, limit: 50 }),
  ]);
  const { booking, attention, consumerName, consumerEmail } = staffBooking;
  const isAdmin = user.platformRole === "Admin";
  const notice = noticeText(notices, query.notice);
  const refundable = payment ? toInt(payment.refundable) : 0;
  const waiting = payment?.refunds.filter((refund) => refund.status === "PendingApproval") ?? [];
  const canComplete = isAdmin && (booking.status === "Confirmed" || booking.status === "InProgress");

  return (
    <Page title={`Booking ${booking.reference}`}>
      <BackLink href="/admin/bookings">Bookings</BackLink>
      <div className="grid max-w-3xl gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <Card className="grid gap-4">
          <div className="flex flex-wrap items-center gap-2">
            <BookingStatusBadge booking={booking} />
            {attention !== "None" ? <StatusBadge status={attentionLabel(attention)} tone="attention" /> : null}
          </div>
          <BookingFacts booking={booking} />
          <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
            <dt className="text-muted">Customer</dt>
            <dd className="font-medium">
              {consumerName} ({consumerEmail})
            </dd>
            <dt className="text-muted">Provider</dt>
            <dd>
              <Link href={`/admin/providers/${booking.providerId}`} className="font-medium text-primary underline">
                {booking.providerName}
              </Link>
            </dd>
            {booking.cancellationReason ? (
              <>
                <dt className="text-muted">Cancelled because</dt>
                <dd className="font-medium">{booking.cancellationReason}</dd>
              </>
            ) : null}
          </dl>
        </Card>

        <Card>
          <h2 className="text-base font-semibold">Payment</h2>
          {!payment ? (
            <p className="mt-2 text-sm text-muted">This booking has no payment.</p>
          ) : (
            <div className="mt-3 grid gap-4">
              <p className="text-sm">
                <StatusBadge status={payment.status} /> {formatMoney(payment.amount, payment.currency)} charged through {payment.processor},{" "}
                {formatMoney(payment.refundedAmount, payment.currency)} refunded.
              </p>
              {payment.ledger.length > 0 ? (
                <AdminTable label="Ledger table" caption="Ledger lines of this booking" minWidth="32rem" head={["When", "Line", "Amount", "Processor reference"]}>
                  {payment.ledger.map((line) => (
                    <tr key={line.id} className="border-t border-border">
                      <td className="px-4 py-3">{formatDateTime(line.occurredAtUtc)}</td>
                      <td className="px-4 py-3">{line.type}</td>
                      <td className="px-4 py-3">{formatMoney(line.amount, line.currency)}</td>
                      <td className="px-4 py-3 break-all text-muted">{line.processorReference}</td>
                    </tr>
                  ))}
                </AdminTable>
              ) : null}
              {payment.refunds.length > 0 ? (
                <div>
                  <h3 className="text-sm font-semibold">Refunds by staff</h3>
                  <ul className="mt-2 grid gap-2">
                    {payment.refunds.map((refund) => (
                      <li key={refund.id} className="rounded-lg border border-border px-3 py-2 text-sm">
                        <span className="font-medium">{formatMoney(refund.amount, refund.currency)}</span>{" "}
                        <StatusBadge status={refundStatusLabel(refund.status)} tone={refundStatusTone(refund.status)} />
                        <span className="block text-muted">
                          Asked by {refund.requestedByName} on {formatDateTime(refund.requestedAtUtc)}: {refund.reason}
                        </span>
                        {refund.decidedByName ? (
                          <span className="block text-muted">
                            {refund.status === "Rejected" ? "Rejected" : "Approved"} by {refund.decidedByName}
                            {refund.decisionReason ? `: ${refund.decisionReason}` : ""}
                          </span>
                        ) : null}
                      </li>
                    ))}
                  </ul>
                </div>
              ) : null}
            </div>
          )}
        </Card>

        {isAdmin && waiting.length > 0 ? (
          <Card>
            <h2 className="text-base font-semibold">Refunds waiting for approval</h2>
            <p className="mt-1 text-sm text-muted">A refund of this size needs an admin other than the one who asked for it.</p>
            <div className="mt-3 grid gap-4">
              {waiting.map((refund) => (
                <RefundDecisionForm key={refund.id} refundId={refund.id} returnTo={here} subject={`${formatMoney(refund.amount, refund.currency)} for ${booking.reference}`} />
              ))}
            </div>
          </Card>
        ) : null}

        {isAdmin && payment && refundable > 0 ? (
          <Card>
            <h2 className="text-base font-semibold">Refund the customer</h2>
            {caseId ? <p className="mt-1 text-sm text-muted">This refund will be linked to the support case you came from.</p> : null}
            <div className="mt-3">
              <RefundForm
                bookingId={booking.id}
                caseId={caseId}
                returnTo={here}
                refundable={formatMoney(refundable, payment.currency)}
                thresholdNote={`Refunds of ${formatMoney(payment.approvalThreshold, payment.currency)} or more need a second admin to approve them.`}
              />
            </div>
          </Card>
        ) : null}

        {isAdmin && (booking.canCancel || canComplete) ? (
          <Card>
            <h2 className="text-base font-semibold">Settle this booking</h2>
            <div className="mt-3 grid gap-6">
              {canComplete ? <CompleteBookingForm bookingId={booking.id} /> : null}
              {booking.canCancel ? (
                <CancelBookingForm bookingId={booking.id} returnTo={here} reasonRequired note="Cancelling as staff refunds the customer in full and tells both sides." />
              ) : null}
            </div>
          </Card>
        ) : null}

        <Card>
          <h2 className="text-base font-semibold">Support cases</h2>
          {cases.length === 0 ? (
            <p className="mt-2 text-sm text-muted">Nobody has reported a problem with this booking.</p>
          ) : (
            <ul className="mt-2 grid gap-2">
              {cases.map((supportCase) => (
                <li key={supportCase.id} className="flex flex-wrap items-center gap-x-3 rounded-lg border border-border px-3 py-1 text-sm">
                  <Link href={`/admin/cases/${supportCase.id}`} className={adminLink}>
                    {supportCase.reference}
                  </Link>
                  <span>{caseKindLabel(supportCase.kind)}</span>
                  <StatusBadge status={caseStatusLabel(supportCase.status)} tone={caseStatusTone(supportCase.status)} />
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card>
          <h2 className="text-base font-semibold">History</h2>
          {trail.length === 0 ? (
            <p className="mt-2 text-sm text-muted">Nothing is recorded for this booking.</p>
          ) : (
            <ol className="mt-2 grid gap-2 text-sm">
              {trail.map((entry) => (
                <li key={String(entry.id)} className="rounded-lg border border-border px-3 py-2">
                  <span className="font-medium">{auditActionLabel(entry.action)}</span>{" "}
                  <span className="text-muted">
                    {formatDateTime(entry.occurredAtUtc)} by {entry.actorName ?? entry.actorKind}
                  </span>
                  {entry.reason ? <span className="block">{entry.reason}</span> : null}
                </li>
              ))}
            </ol>
          )}
        </Card>
      </div>
    </Page>
  );
}
