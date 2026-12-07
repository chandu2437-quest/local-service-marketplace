import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { formatMoney, toInt } from "@/business-objects/money";
import { findingLabel, formatDateTime, refundStatusLabel, refundStatusTone } from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { RefundDecisionForm, RunReconciliationButton } from "@/components/admin/operations-forms";
import { AdminNav, AdminTable, NoAdminAccess, adminLink } from "@/components/admin/shared";
import { noticeText } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { requireUser } from "@/managers/auth-manager";
import { getReconciliation, listRefunds } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Payments (admin)" };

const notices = {
  reconciled: "The books were checked just now.",
  "refund-approved": "Refund approved and issued. The customer is told by email.",
  "refund-rejected": "Refund rejected. Nothing was refunded.",
};

export default function AdminPaymentsPage({ searchParams }: PageProps<"/admin/payments">) {
  return (
    <Page icon="shield" tone="violet" title="Payments" intro="Refunds waiting for a second admin, and whether the payment records add up.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading payments">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Payments searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Payments({ searchParams }: Pick<PageProps<"/admin/payments">, "searchParams">) {
  const user = await requireUser("/admin/payments");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const [refunds, reconciliation] = await Promise.all([listRefunds("/admin/payments"), getReconciliation("/admin/payments")]);
  const notice = noticeText(notices, (await searchParams).notice);
  const isAdmin = user.platformRole === "Admin";
  const waiting = refunds.filter((refund) => refund.status === "PendingApproval");
  const decided = refunds.filter((refund) => refund.status !== "PendingApproval").slice(0, 25);
  const latest = reconciliation.latest;

  return (
    <div className="flex flex-col gap-8">
      <AdminNav current="/admin/payments" />
      {notice ? (
        <div className="-mt-8">
          <Notice>{notice}</Notice>
        </div>
      ) : null}

      <section aria-labelledby="waiting-heading" className={notice ? "" : "-mt-8"}>
        <h2 id="waiting-heading" className="text-lg font-semibold">
          Refunds waiting for approval
        </h2>
        <p className="mt-1 text-sm text-muted">Large refunds need an admin other than the one who asked for them.</p>
        <div className="mt-3 grid gap-3">
          {waiting.length === 0 ? (
            <EmptyState title="No refund is waiting" />
          ) : (
            waiting.map((refund) => (
              <Card key={refund.id} className="grid gap-3">
                <p className="text-sm">
                  <span className="text-base font-semibold">{formatMoney(refund.amount, refund.currency)}</span> for booking{" "}
                  <Link href={`/admin/bookings/${refund.bookingId}`} className="font-medium text-primary underline">
                    {refund.bookingReference}
                  </Link>
                  <span className="block text-muted">
                    Asked by {refund.requestedByName} on {formatDateTime(refund.requestedAtUtc)}: {refund.reason}
                  </span>
                </p>
                {isAdmin ? (
                  <RefundDecisionForm refundId={refund.id} returnTo="/admin/payments" subject={`${formatMoney(refund.amount, refund.currency)} for ${refund.bookingReference}`} />
                ) : null}
              </Card>
            ))
          )}
        </div>
      </section>

      <section aria-labelledby="reconciliation-heading" id="reconciliation">
        <h2 id="reconciliation-heading" className="text-lg font-semibold">
          Do the books add up?
        </h2>
        <p className="mt-1 max-w-2xl text-sm text-muted">
          Each check compares recent payments with their ledger lines, their bookings and the payment processor&apos;s own record. It only reports; nothing is changed.
        </p>
        <div className="mt-3 grid gap-4">
          {!latest ? (
            <EmptyState title="The books have not been checked yet" />
          ) : (
            <Card className="grid gap-2 text-sm">
              <p>
                <StatusBadge
                  status={toInt(latest.findingCount) === 0 ? "Everything adds up" : `${latest.findingCount} to look at`}
                  tone={toInt(latest.findingCount) === 0 ? "positive" : "critical"}
                />{" "}
                Last checked {formatDateTime(latest.finishedAtUtc)} ({latest.trigger === "schedule" ? "automatically" : "by an admin"}).
              </p>
              <p>
                {latest.paymentsChecked} payments checked: {formatMoney(latest.chargedTotal, latest.currency || "USD")} charged,{" "}
                {formatMoney(latest.refundedTotal, latest.currency || "USD")} refunded.{" "}
                {toInt(latest.processorChecked) > 0
                  ? `${latest.processorChecked} were compared with the payment processor.`
                  : "None were compared with the payment processor (the sandbox processor keeps no record)."}
              </p>
              {latest.processorUnavailable ? (
                <p className="text-critical">The payment processor stopped answering during this check, so the rest was compared with the ledger only.</p>
              ) : null}
              {latest.truncated ? <p className="text-critical">More payments changed than one check covers; the newest were checked.</p> : null}
            </Card>
          )}
          {isAdmin ? <RunReconciliationButton /> : null}
          {reconciliation.findings.length > 0 ? (
            <AdminTable label="Findings table" caption="Payments that do not add up" minWidth="44rem" head={["Booking", "Problem", "Details"]}>
              {reconciliation.findings.map((finding) => (
                <tr key={finding.id} className="border-t border-border">
                  <th scope="row" className="px-4 py-1 font-medium">
                    <Link href={`/admin/bookings/${finding.bookingId}`} className={adminLink}>
                      {finding.bookingReference || "Unknown booking"}
                    </Link>
                  </th>
                  <td className="px-4 py-3">{findingLabel(finding.kind)}</td>
                  <td className="px-4 py-3">{finding.detail}</td>
                </tr>
              ))}
            </AdminTable>
          ) : null}
        </div>
      </section>

      <section aria-labelledby="decided-heading">
        <h2 id="decided-heading" className="text-lg font-semibold">
          Recent refunds by staff
        </h2>
        <div className="mt-3">
          {decided.length === 0 ? (
            <EmptyState title="No refunds yet" description="Refunds from cancellations are not listed here; they are on each booking." />
          ) : (
            <AdminTable label="Refunds table" caption="Refunds staff issued or rejected" minWidth="52rem" head={["Booking", "Amount", "Asked by", "Reason", "Outcome"]}>
              {decided.map((refund) => (
                <tr key={refund.id} className="border-t border-border">
                  <th scope="row" className="px-4 py-1 font-medium">
                    <Link href={`/admin/bookings/${refund.bookingId}`} className={adminLink}>
                      {refund.bookingReference}
                    </Link>
                  </th>
                  <td className="px-4 py-3">{formatMoney(refund.amount, refund.currency)}</td>
                  <td className="px-4 py-3">
                    {refund.requestedByName}
                    <span className="block text-muted">{formatDateTime(refund.requestedAtUtc)}</span>
                  </td>
                  <td className="px-4 py-3">{refund.reason}</td>
                  <td className="px-4 py-3">
                    <StatusBadge status={refundStatusLabel(refund.status)} tone={refundStatusTone(refund.status)} />
                    {refund.decidedByName ? <span className="mt-1 block text-muted">by {refund.decidedByName}</span> : null}
                  </td>
                </tr>
              ))}
            </AdminTable>
          )}
        </div>
      </section>
    </div>
  );
}
