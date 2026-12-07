import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { first } from "@/business-objects/discovery";
import { caseKindLabel, caseStatusLabel, caseStatusTone, formatDateTime } from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { AdminNav, AdminTable, FilterLinks, NoAdminAccess, adminLink } from "@/components/admin/shared";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { requireUser } from "@/managers/auth-manager";
import { listCasesForStaff } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Support cases (admin)" };

const views = [
  { key: "", href: "/admin/cases", label: "Open", empty: "No open cases" },
  { key: "mine", href: "/admin/cases?view=mine", label: "Mine", empty: "You have no open cases" },
  { key: "overdue", href: "/admin/cases?view=overdue", label: "Overdue", empty: "Nothing is overdue" },
  { key: "all", href: "/admin/cases?view=all", label: "All, with resolved", empty: "No cases yet" },
];

export default function AdminCasesPage({ searchParams }: PageProps<"/admin/cases">) {
  return (
    <Page icon="inbox" tone="amber" title="Support cases" intro="Problems customers and providers reported with a booking. The ones waiting longest are first.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading cases">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Cases searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Cases({ searchParams }: Pick<PageProps<"/admin/cases">, "searchParams">) {
  const user = await requireUser("/admin/cases");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const wanted = first((await searchParams).view);
  const view = views.find((v) => v.key === wanted) ?? views[0];
  const cases = await listCasesForStaff("/admin/cases", {
    openOnly: view.key !== "all",
    mineOnly: view.key === "mine",
    overdueOnly: view.key === "overdue",
  });

  return (
    <div className="flex flex-col gap-6">
      <AdminNav current="/admin/cases" />
      <div className="-mt-6">
        <FilterLinks label="Which cases" current={view.href} options={views} />
      </div>
      {cases.length === 0 ? (
        <EmptyState title={view.empty} description="A case appears here when someone reports a problem with a booking." />
      ) : (
        <AdminTable label="Cases table" caption="Support cases" minWidth="56rem" head={["Case", "About", "Reported by", "Answer due", "Handled by", "Status"]}>
          {cases.map((supportCase) => (
            <tr key={supportCase.id} className="border-t border-border">
              <th scope="row" className="px-4 py-1 font-medium">
                <Link href={`/admin/cases/${supportCase.id}`} className={adminLink}>
                  {supportCase.reference}
                </Link>
              </th>
              <td className="px-4 py-3">
                {caseKindLabel(supportCase.kind)}
                <span className="block text-muted">
                  {supportCase.bookingReference}, {supportCase.serviceName}
                </span>
              </td>
              <td className="px-4 py-3">
                {supportCase.openedByName}
                <span className="block text-muted">{supportCase.openedAs}</span>
              </td>
              <td className="px-4 py-3">
                {formatDateTime(supportCase.dueAtUtc)}
                {supportCase.overdue ? (
                  <span className="mt-1 block">
                    <StatusBadge status="Overdue" tone="critical" />
                  </span>
                ) : null}
              </td>
              <td className="px-4 py-3">{supportCase.ownerName ?? "Nobody yet"}</td>
              <td className="px-4 py-3">
                <StatusBadge status={caseStatusLabel(supportCase.status)} tone={caseStatusTone(supportCase.status)} />
              </td>
            </tr>
          ))}
        </AdminTable>
      )}
    </div>
  );
}
