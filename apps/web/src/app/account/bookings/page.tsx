import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { formatWhen } from "@/business-objects/booking";
import { BookingStatusBadge } from "@/components/booking/booking-summary";
import { BackLink } from "@/components/business/shared";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { listMyBookings } from "@/managers/booking-manager";

export const metadata: Metadata = { title: "Your bookings" };

export default function MyBookingsPage() {
  return (
    <Page icon="calendar" tone="teal" title="Your bookings">
      <BackLink href="/account">Your account</BackLink>
      <Suspense
        fallback={
          <LoadingRegion label="Loading your bookings">
            <Skeleton className="h-40" />
          </LoadingRegion>
        }
      >
        <Bookings />
      </Suspense>
    </Page>
  );
}

async function Bookings() {
  const bookings = await listMyBookings("/account/bookings");
  if (bookings.length === 0)
    return (
      <EmptyState
        title="No bookings yet"
        description="Find a service, compare prices and book a time that suits you."
        action={<ButtonLink href="/">Find services</ButtonLink>}
      />
    );
  return (
    <ul className="grid gap-3">
      {bookings.map((booking) => (
        <li key={booking.id}>
          <Card className="flex flex-wrap items-center justify-between gap-3">
            <div className="grid gap-1">
              <h2 className="text-base">
                <Link href={`/bookings/${booking.id}`} className="font-semibold underline decoration-border underline-offset-4 hover:decoration-primary">
                  {booking.serviceName} with {booking.providerName}
                </Link>
              </h2>
              <p className="text-sm text-muted">
                {formatWhen(booking.startUtc, booking.timeZoneId)} · {booking.reference} · <Price amount={booking.total} currency={booking.currency} />
              </p>
            </div>
            <BookingStatusBadge booking={booking} />
          </Card>
        </li>
      ))}
    </ul>
  );
}
