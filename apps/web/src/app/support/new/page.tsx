import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { first } from "@/business-objects/discovery";
import { BookingFacts } from "@/components/booking/booking-summary";
import { BackLink } from "@/components/business/shared";
import { ReportProblemForm } from "@/components/support/forms";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { getBooking } from "@/managers/booking-manager";

export const metadata: Metadata = { title: "Report a problem" };

export default function ReportProblemPage(props: PageProps<"/support/new">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the booking" />}>
      <ReportProblem {...props} />
    </Suspense>
  );
}

async function ReportProblem({ searchParams }: PageProps<"/support/new">) {
  const bookingId = first((await searchParams).booking);
  if (!bookingId) notFound();
  const booking = await getBooking(bookingId, `/support/new?booking=${bookingId}`);
  if (!booking) notFound();

  return (
    <Page
      icon="inbox"
      tone="amber"
      title="Report a problem"
      intro="Tell our support team what went wrong with this booking. We read every report and answer by email and on this site."
    >
      <BackLink href={`/bookings/${booking.id}`}>Booking {booking.reference}</BackLink>
      <div className="grid max-w-2xl gap-4">
        <Card>
          <h2 className="text-base font-semibold">The booking</h2>
          <div className="mt-3">
            <BookingFacts booking={booking} />
          </div>
        </Card>
        <Card>
          <ReportProblemForm bookingId={booking.id} />
        </Card>
      </div>
    </Page>
  );
}
