import type { Metadata } from "next";
import { Suspense } from "react";
import { formatDateTime } from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { RetryDeadLetterButton } from "@/components/admin/operations-forms";
import { AdminNav, AdminTable, NoAdminAccess } from "@/components/admin/shared";
import { noticeText } from "@/components/business/shared";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { requireUser } from "@/managers/auth-manager";
import { listDeadLetters, listFeatureFlags } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "System (admin)" };

const notices = { retried: "Queued again. It is tried within a few seconds." };

/** Feature names as words: "CustomerRequests" -> "Customer requests". */
const words = (name: string) => name.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/^(.)(.*)$/, (_, head: string, tail: string) => head + tail.toLowerCase());

export default function AdminSystemPage({ searchParams }: PageProps<"/admin/system">) {
  return (
    <Page icon="bolt" tone="amber" title="System" intro="Notifications and follow-up work that failed, and which features are switched on here.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading system status">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <SystemStatus searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function SystemStatus({ searchParams }: Pick<PageProps<"/admin/system">, "searchParams">) {
  const user = await requireUser("/admin/system");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const [deadLetters, flags] = await Promise.all([listDeadLetters("/admin/system"), listFeatureFlags("/admin/system")]);
  const notice = noticeText(notices, (await searchParams).notice);
  const isAdmin = user.platformRole === "Admin";

  return (
    <div className="flex flex-col gap-8">
      <AdminNav current="/admin/system" />
      {notice ? (
        <div className="-mt-8">
          <Notice>{notice}</Notice>
        </div>
      ) : null}

      <section aria-labelledby="failed-heading" className={notice ? "" : "-mt-8"}>
        <h2 id="failed-heading" className="text-lg font-semibold">
          Failed notifications and follow-up work
        </h2>
        <p className="mt-1 max-w-2xl text-sm text-muted">
          Emails and follow-up steps are tried several times. What still fails is set aside here, so one problem cannot hold up the rest.
        </p>
        <div className="mt-3">
          {deadLetters.length === 0 ? (
            <EmptyState title="Nothing has failed" />
          ) : (
            <AdminTable label="Failed events table" caption="Events that were set aside" minWidth="48rem" head={["Event", "Happened", "Set aside", "Tries", "Last failure", "Action"]}>
              {deadLetters.map((letter) => (
                <tr key={letter.id} className="border-t border-border">
                  <th scope="row" className="px-4 py-3 font-medium">
                    {letter.type}
                  </th>
                  <td className="px-4 py-3">{formatDateTime(letter.occurredAtUtc)}</td>
                  <td className="px-4 py-3">{formatDateTime(letter.setAsideAtUtc)}</td>
                  <td className="px-4 py-3">{letter.attempts}</td>
                  <td className="px-4 py-3">{letter.lastError ?? "Unknown"}</td>
                  <td className="px-4 py-2">{isAdmin ? <RetryDeadLetterButton eventId={letter.id} subject={`${letter.type} of ${formatDateTime(letter.occurredAtUtc)}`} /> : null}</td>
                </tr>
              ))}
            </AdminTable>
          )}
        </div>
      </section>

      <section aria-labelledby="flags-heading">
        <h2 id="flags-heading" className="text-lg font-semibold">
          Features
        </h2>
        <p className="mt-1 text-sm text-muted">Features are switched on or off in the deployment&apos;s configuration, not here.</p>
        <ul className="mt-3 grid max-w-md gap-2">
          {flags.map((flag) => (
            <li key={flag.name} className="flex items-center justify-between gap-3 rounded-lg border border-border px-3 py-2 text-sm">
              <span className="font-medium">{words(flag.name)}</span>
              <StatusBadge status={flag.enabled ? "On" : "Off"} tone={flag.enabled ? "positive" : "neutral"} />
            </li>
          ))}
        </ul>
      </section>
    </div>
  );
}
