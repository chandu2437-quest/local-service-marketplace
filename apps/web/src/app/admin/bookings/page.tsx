import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { bookingStatusLabel, formatWhen, type BookingStatus } from "@/business-objects/booking";
import { first } from "@/business-objects/discovery";
import { formatMoney } from "@/business-objects/money";
import { attentionLabel } from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { AdminNav, AdminTable, FilterLinks, NoAdminAccess, adminLink } from "@/components/admin/shared";
import { BookingStatusBadge } from "@/components/booking/booking-summary";
import { buttonClass } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { requireUser } from "@/managers/auth-manager";
import { listBookingsForStaff, staffListLimit } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Bookings (admin)" };

const statuses: BookingStatus[] = ["PaymentPending", "Confirmed", "InProgress", "Completed", "Cancelled", "Expired"];

export default function AdminBookingsPage({ searchParams }: PageProps<"/admin/bookings">) {
  return (
    <Page icon="calendar" tone="sky" title="Bookings" intro="Every booking on the platform. Find one by its reference, or see the ones that need a look.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading bookings">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Bookings searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Bookings({ searchParams }: Pick<PageProps<"/admin/bookings">, "searchParams">) {
  const user = await requireUser("/admin/bookings");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const query = await searchParams;
  const search = first(query.q)?.trim().slice(0, 100) ?? "";
  const attentionOnly = first(query.view) === "attention";
  const status = statuses.find((s) => s === first(query.status));
  const bookings = await listBookingsForStaff("/admin/bookings", { search, attentionOnly: attentionOnly && !search, status: search ? undefined : status });
  const current = search ? "" : attentionOnly ? "/admin/bookings?view=attention" : status ? `/admin/bookings?status=${status}` : "/admin/bookings";

  return (
    <div className="flex flex-col gap-6">
      <AdminNav current="/admin/bookings" />
      <form action="/admin/bookings" method="get" role="search" className="-mt-6 flex flex-wrap items-end gap-2">
        <div>
          <label htmlFor="booking-search" className="block text-sm font-medium">
            Find a booking
          </label>
          <input
            id="booking-search"
            name="q"
            type="search"
            defaultValue={search}
            maxLength={100}
            placeholder="Reference, for example BK-1A2B3C4D"
            className="mt-1 block min-h-11 w-80 max-w-full rounded-lg border border-border bg-background px-3 text-base"
          />
        </div>
        <button type="submit" className={buttonClass("secondary")}>
          Search
        </button>
        {search ? (
          <Link href="/admin/bookings" className={buttonClass("ghost")}>
            Clear
          </Link>
        ) : null}
      </form>
      <FilterLinks
        label="Which bookings"
        current={current}
        options={[
          { href: "/admin/bookings", label: "All" },
          { href: "/admin/bookings?view=attention", label: "Needs attention" },
          ...statuses.map((s) => ({ href: `/admin/bookings?status=${s}`, label: bookingStatusLabel(s) })),
        ]}
      />
      {bookings.length >= staffListLimit ? <p className="text-sm text-muted">Showing the {staffListLimit} newest bookings.</p> : null}
      {bookings.length === 0 ? (
        <EmptyState
          title={search ? "No booking has that reference" : attentionOnly ? "No booking needs attention" : "No bookings"}
          description={search ? "Check the reference: it starts with BK- and has eight letters or digits." : undefined}
        />
      ) : (
        <AdminTable label="Bookings table" caption="Bookings with their status" minWidth="56rem" head={["Booking", "Service", "When", "Customer", "Total", "Status"]}>
          {bookings.map(({ booking, attention, consumerName }) => (
            <tr key={booking.id} className="border-t border-border">
              <th scope="row" className="px-4 py-1 font-medium">
                <Link href={`/admin/bookings/${booking.id}`} className={adminLink}>
                  {booking.reference}
                </Link>
              </th>
              <td className="px-4 py-3">
                {booking.serviceName}
                <span className="block text-muted">{booking.providerName}</span>
              </td>
              <td className="px-4 py-3">{formatWhen(booking.startUtc, booking.timeZoneId)}</td>
              <td className="px-4 py-3">{consumerName}</td>
              <td className="px-4 py-3">{formatMoney(booking.total, booking.currency)}</td>
              <td className="px-4 py-3">
                <BookingStatusBadge booking={booking} />
                {attention !== "None" ? (
                  <span className="mt-1 block">
                    <StatusBadge status={attentionLabel(attention)} tone="attention" />
                  </span>
                ) : null}
              </td>
            </tr>
          ))}
        </AdminTable>
      )}
    </div>
  );
}
