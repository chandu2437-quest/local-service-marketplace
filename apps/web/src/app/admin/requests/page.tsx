import type { Metadata } from "next";
import { Suspense } from "react";
import { formatMoney } from "@/business-objects/money";
import { formatDateTime } from "@/business-objects/operations";
import { offerStatusLabel, requestStatusLabel, requestStatusTone } from "@/business-objects/request";
import { isPlatformStaff } from "@/business-objects/user";
import { AdminNav, AdminTable, NoAdminAccess } from "@/components/admin/shared";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { requireUser } from "@/managers/auth-manager";
import { listRequestsForStaff } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Requests (admin)" };

export default function AdminRequestsPage() {
  return (
    <Page icon="search" tone="teal" title="Customer requests" intro="What customers asked for, how many providers were invited and what they offered. Newest first; read-only.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading requests">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Requests />
      </Suspense>
    </Page>
  );
}

async function Requests() {
  const user = await requireUser("/admin/requests");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const requests = await listRequestsForStaff("/admin/requests");

  return (
    <div className="flex flex-col gap-6">
      <AdminNav current="/admin/requests" />
      {requests.length === 0 ? (
        <EmptyState title="No requests yet" description="Requests appear here when customers post them." />
      ) : (
        <AdminTable label="Requests table" caption="Customer requests and their offers" minWidth="56rem" head={["Request", "Where", "Posted", "Invited", "Offers", "Status"]}>
          {requests.map((request) => (
            <tr key={request.id} className="border-t border-border align-top">
              <th scope="row" className="px-4 py-3 font-medium">
                {request.reference}
                <span className="block font-normal text-muted">{request.categoryName}</span>
              </th>
              <td className="px-4 py-3">
                {request.city}, {request.region} {request.postalCode}
              </td>
              <td className="px-4 py-3">{formatDateTime(request.createdAtUtc)}</td>
              <td className="px-4 py-3">{request.invitedProviders}</td>
              <td className="px-4 py-3">
                {request.offers.length === 0 ? (
                  <span className="text-muted">None</span>
                ) : (
                  <ul className="grid gap-1">
                    {request.offers.map((offer) => (
                      <li key={offer.id}>
                        {offer.providerName}: {formatMoney(offer.amount, offer.currency)} <span className="text-muted">({offerStatusLabel(offer.status)})</span>
                      </li>
                    ))}
                  </ul>
                )}
              </td>
              <td className="px-4 py-3">
                <StatusBadge status={requestStatusLabel(request.status)} tone={requestStatusTone(request.status)} />
              </td>
            </tr>
          ))}
        </AdminTable>
      )}
    </div>
  );
}
