import type { Metadata } from "next";
import { Suspense } from "react";
import { formatWhen, timeZoneLabel } from "@/business-objects/booking";
import { BookingFacts, BookingStatusBadge } from "@/components/booking/booking-summary";
import { CancelBookingForm, HoursForm, MoveBookingButton, RemoveTimeOffButton, SetUpPayoutsButton, TimeOffForm } from "@/components/booking/forms";
import { BackLink, NoBusinessAccess, noticeText } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { getPayoutAccount, getProviderCalendar, listProviderBookings } from "@/managers/booking-manager";
import { getProviderWorkspace } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Calendar and bookings" };

const notices = {
  hours: "Working hours saved.",
  timeoff: "That time is now blocked.",
  "timeoff-removed": "Time off removed.",
  payouts: "Payouts are set up. Customers can now book and pay online.",
  started: "Job started.",
  completed: "Job marked as completed.",
  cancelled: "The booking was cancelled and the customer refunded.",
};

export default function CalendarPage(props: PageProps<"/business/[providerId]/calendar">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your calendar" />}>
      <Calendar {...props} />
    </Suspense>
  );
}

async function Calendar({ params, searchParams }: PageProps<"/business/[providerId]/calendar">) {
  const [{ providerId }, query] = await Promise.all([params, searchParams]);
  const path = `/business/${providerId}/calendar`;
  const data = await loadOrNoAccess(async () => {
    const workspace = await getProviderWorkspace(providerId, path);
    const [calendar, payouts, bookings] = await Promise.all([
      getProviderCalendar(providerId, path),
      getPayoutAccount(providerId, path),
      listProviderBookings(providerId, path),
    ]);
    return { workspace, calendar, payouts, bookings };
  });
  if (!data) return <NoBusinessAccess title="Calendar and bookings" />;
  const { workspace, calendar, payouts, bookings } = data;
  const zone = workspace.timeZoneId;
  const notice = noticeText(notices, query.notice);
  const isOwner = workspace.myRole === "Owner";
  const open = bookings.filter((booking) => booking.status === "Confirmed" || booking.status === "InProgress" || booking.status === "PaymentPending");
  const closed = bookings.filter((booking) => !open.includes(booking));

  return (
    <Page title="Calendar and bookings" intro={`${workspace.displayName}. All times are in ${timeZoneLabel(zone)}.`}>
      <BackLink href={`/business/${providerId}`}>{workspace.displayName}</BackLink>
      <div className="grid gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <Card>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="text-lg font-semibold">Online payments</h2>
            <StatusBadge status={payouts.status === "Ready" ? "Ready" : payouts.status === "Pending" ? "In review" : "Not set up"} tone={payouts.status === "Ready" ? "positive" : "attention"} />
          </div>
          {payouts.status === "Ready" ? (
            <p className="mt-2 text-sm text-muted">
              Customers can book and pay online.{payouts.processor === "Sandbox" ? " This preview uses a sandbox processor; no real money moves." : ""}
            </p>
          ) : (
            <>
              <p className="mt-2 text-sm text-muted">
                {payouts.status === "Pending"
                  ? "Our payment partner still needs some details, or is checking the ones you gave. Customers cannot book online until that is done."
                  : "Customers cannot book online until payouts are set up, so the marketplace knows where to send your earnings."}
              </p>
              {isOwner ? (
                <div className="mt-3">
                  <SetUpPayoutsButton providerId={providerId} resume={payouts.status === "Pending"} />
                </div>
              ) : (
                <p className="mt-2 text-sm">Only the owner of this business can set up payouts.</p>
              )}
            </>
          )}
        </Card>

        <section aria-labelledby="jobs-heading" className="grid gap-3">
          <h2 id="jobs-heading" className="text-lg font-semibold">
            Upcoming jobs
          </h2>
          {open.length === 0 ? (
            <EmptyState title="No upcoming jobs" description="Bookings appear here as soon as a customer reserves a time." />
          ) : (
            <ul className="grid gap-3">
              {open.map((booking) => {
                const subject = `${booking.reference}, ${formatWhen(booking.startUtc, zone)}`;
                return (
                  <li key={booking.id}>
                    <Card className="grid gap-3">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <h3 className="text-base font-semibold">
                          {formatWhen(booking.startUtc, zone)} · {booking.reference}
                        </h3>
                        <BookingStatusBadge booking={booking} />
                      </div>
                      <BookingFacts booking={booking} withProvider={false} />
                      {booking.status === "Confirmed" ? <MoveBookingButton bookingId={booking.id} providerId={providerId} step="start" subject={subject} /> : null}
                      {booking.status === "InProgress" ? <MoveBookingButton bookingId={booking.id} providerId={providerId} step="complete" subject={subject} /> : null}
                      {booking.canCancel ? (
                        <details className="rounded-lg border border-border px-3 py-2">
                          <summary className="min-h-11 cursor-pointer py-2 text-sm font-medium">Cancel this booking</summary>
                          <div className="pb-2">
                            <CancelBookingForm
                              bookingId={booking.id}
                              returnTo={path}
                              reasonRequired
                              subject={subject}
                              note="The customer is told why and is refunded in full."
                            />
                          </div>
                        </details>
                      ) : null}
                    </Card>
                  </li>
                );
              })}
            </ul>
          )}
          {closed.length > 0 ? (
            <details>
              <summary className="min-h-11 cursor-pointer py-2 text-sm font-medium">Completed, cancelled and expired ({closed.length})</summary>
              <ul className="mt-2 grid gap-2">
                {closed.map((booking) => (
                  <li key={booking.id} className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border bg-background px-3 py-2 text-sm">
                    <span>
                      {formatWhen(booking.startUtc, zone)} · {booking.serviceName} · {booking.reference}
                    </span>
                    <BookingStatusBadge booking={booking} />
                  </li>
                ))}
              </ul>
            </details>
          ) : null}
        </section>

        <Card>
          <h2 className="text-lg font-semibold">Working hours</h2>
          <p className="mt-1 text-sm text-muted">Customers are only offered times inside these hours. Untick a day you do not work.</p>
          <div className="mt-4">
            <HoursForm providerId={providerId} calendar={calendar} />
          </div>
        </Card>

        <Card>
          <h2 className="text-lg font-semibold">Time off</h2>
          <p className="mt-1 text-sm text-muted">Block part of a day you would normally work. Existing bookings are not changed.</p>
          {calendar.timeOff.length > 0 ? (
            <ul className="mt-3 grid gap-2">
              {calendar.timeOff.map((block) => {
                const subject = `${formatWhen(block.startUtc, zone)} to ${formatWhen(block.endUtc, zone)}`;
                return (
                  <li key={block.id} className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border px-3 py-2 text-sm">
                    <span>
                      {subject}
                      {block.reason ? ` · ${block.reason}` : ""}
                    </span>
                    <RemoveTimeOffButton providerId={providerId} timeOffId={block.id} subject={subject} />
                  </li>
                );
              })}
            </ul>
          ) : null}
          <div className="mt-4">
            <TimeOffForm providerId={providerId} timeZone={zone} />
          </div>
        </Card>
      </div>
    </Page>
  );
}
