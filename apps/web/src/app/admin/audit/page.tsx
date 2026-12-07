import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { first } from "@/business-objects/discovery";
import { toInt } from "@/business-objects/money";
import { auditActionLabel, auditFacts, formatDateTime } from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { AdminNav, AdminTable, NoAdminAccess } from "@/components/admin/shared";
import { buttonClass } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { requireUser } from "@/managers/auth-manager";
import { listAudit } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Audit log (admin)" };

const pageSize = 50;
const kinds = [
  { value: "", label: "Everything" },
  { value: "booking.", label: "Bookings" },
  { value: "refund.", label: "Refunds" },
  { value: "case.", label: "Support cases" },
  { value: "provider.", label: "Providers" },
  { value: "user.", label: "Staff roles" },
  { value: "payments.", label: "Reconciliation" },
];

export default function AdminAuditPage({ searchParams }: PageProps<"/admin/audit">) {
  return (
    <Page icon="lock" tone="rose" title="Audit log" intro="Who did what, and why. Entries cannot be changed or removed.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading the audit log">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Audit searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Audit({ searchParams }: Pick<PageProps<"/admin/audit">, "searchParams">) {
  const user = await requireUser("/admin/audit");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const query = await searchParams;
  const action = kinds.find((kind) => kind.value === first(query.kind))?.value ?? "";
  const before = toInt(first(query.before)) || undefined;
  const entries = await listAudit("/admin/audit", { action: action || undefined, beforeId: before, limit: pageSize });
  const last = entries.at(-1);
  const olderHref = last ? `/admin/audit?${new URLSearchParams({ ...(action ? { kind: action } : {}), before: String(last.id) })}` : null;

  return (
    <div className="flex flex-col gap-6">
      <AdminNav current="/admin/audit" />
      <form action="/admin/audit" method="get" className="-mt-6 flex flex-wrap items-end gap-2">
        <div>
          <label htmlFor="audit-kind" className="block text-sm font-medium">
            Show
          </label>
          <select id="audit-kind" name="kind" defaultValue={action} className="mt-1 block min-h-11 rounded-lg border border-border bg-background px-3 text-base">
            {kinds.map((kind) => (
              <option key={kind.value} value={kind.value}>
                {kind.label}
              </option>
            ))}
          </select>
        </div>
        <button type="submit" className={buttonClass("secondary")}>
          Apply
        </button>
      </form>
      {entries.length === 0 ? (
        <EmptyState title="Nothing recorded" description={before ? "There are no older entries." : undefined} />
      ) : (
        <AdminTable label="Audit log table" caption="Audit log entries, newest first" minWidth="56rem" head={["When", "Who", "What", "About", "Reason and details"]}>
          {entries.map((entry) => (
            <tr key={String(entry.id)} className="border-t border-border align-top">
              <td className="px-4 py-3 whitespace-nowrap">{formatDateTime(entry.occurredAtUtc)}</td>
              <td className="px-4 py-3">
                {entry.actorName ?? (entry.actorKind === "system" ? "The system" : "Unknown")}
                <span className="block text-muted">{entry.actorKind}</span>
              </td>
              <th scope="row" className="px-4 py-3 font-medium">
                {auditActionLabel(entry.action)}
              </th>
              <td className="px-4 py-3">
                {entry.entityType === "Booking" ? (
                  <Link href={`/admin/bookings/${entry.entityId}`} className="text-primary underline">
                    Booking
                  </Link>
                ) : entry.entityType === "Case" ? (
                  <Link href={`/admin/cases/${entry.entityId}`} className="text-primary underline">
                    Case
                  </Link>
                ) : entry.entityType === "Provider" ? (
                  <Link href={`/admin/providers/${entry.entityId}`} className="text-primary underline">
                    Provider
                  </Link>
                ) : (
                  entry.entityType
                )}
              </td>
              <td className="px-4 py-3">
                {entry.reason ? <span className="block">{entry.reason}</span> : null}
                <span className="block break-all text-muted">
                  {auditFacts(entry.dataJson)
                    .map((fact) => `${fact.name}: ${fact.value}`)
                    .join(", ")}
                </span>
              </td>
            </tr>
          ))}
        </AdminTable>
      )}
      <div className="flex flex-wrap gap-3">
        {before ? (
          <Link href={action ? `/admin/audit?kind=${action}` : "/admin/audit"} className={buttonClass("secondary")}>
            Back to newest
          </Link>
        ) : null}
        {olderHref && entries.length === pageSize ? (
          <Link href={olderHref} className={buttonClass("secondary")}>
            Older entries
          </Link>
        ) : null}
      </div>
    </div>
  );
}
