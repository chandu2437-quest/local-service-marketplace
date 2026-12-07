import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { BookingFacts, BookingStatusBadge } from "@/components/booking/booking-summary";
import { CancelBookingForm } from "@/components/booking/forms";
import { first } from "@/business-objects/discovery";
import { noticeText } from "@/components/business/shared";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { ReviewForm } from "@/components/growth/forms";
import { ReviewCard } from "@/components/growth/reviews";
import { getBooking } from "@/managers/booking-manager";
import { getBookingReview } from "@/managers/growth-manager";

export const metadata: Metadata = { title: "Booking" };

const notices = {
  paid: "Payment received. Your booking is confirmed.",
  cancelled: "The booking was cancelled.",
  reviewed: "Thank you. Your review is published.",
};

const explanations: Record<string, string> = {
  PaymentPending: "Your time is reserved while you pay. It is released if payment does not arrive in time.",
  Confirmed: "You're booked. The provider has your address and will arrive at the time shown.",
  InProgress: "The provider has started the job.",
  Completed: "This job is done.",
  Expired: "Payment did not arrive in time, so the time was released. You can book again from a fresh price.",
  Cancelled: "This booking was cancelled.",
};

export default function BookingPage(props: PageProps<"/bookings/[bookingId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your booking" />}>
      <BookingDetails {...props} />
    </Suspense>
  );
}

async function BookingDetails({ params, searchParams }: PageProps<"/bookings/[bookingId]">) {
  const [{ bookingId }, query] = await Promise.all([params, searchParams]);
  const path = `/bookings/${bookingId}`;
  const booking = await getBooking(bookingId, path);
  if (!booking) notFound();
  // Only the customer of a finished job can review it; for anyone else there is nothing to show.
  const reviewState = booking.status === "Completed" ? await getBookingReview(bookingId, path) : null;
  // Coming back from the payment partner's page proves nothing: the booking's own status says whether it is paid.
  const returned = first(query.notice) === "returned";
  const notice = !returned
    ? noticeText(notices, query.notice)
    : booking.status === "Confirmed"
      ? notices.paid
      : booking.status === "PaymentPending"
        ? "Thank you. Your payment is being confirmed, which usually takes a few seconds. Reload this page to see the result."
        : null;

  return (
    <Page title={`Booking ${booking.reference}`}>
      <div className="grid max-w-2xl gap-4">
        {notice ? <Notice>{notice}</Notice> : null}
        <Card className="grid gap-4">
          <div className="flex flex-wrap items-center gap-2">
            <BookingStatusBadge booking={booking} />
            <p className="text-sm">{explanations[booking.status]}</p>
          </div>
          <BookingFacts booking={booking} />
          <div className="flex flex-wrap gap-3">
            {booking.status === "PaymentPending" ? <ButtonLink href={`/checkout/pay/${booking.id}`}>Pay now</ButtonLink> : null}
            {booking.status === "Expired" ? <ButtonLink href={`/quote?service=${booking.serviceId}`}>Get a fresh price</ButtonLink> : null}
            <ButtonLink href="/account/bookings" variant="secondary">
              All your bookings
            </ButtonLink>
          </div>
        </Card>
        {reviewState?.review ? (
          <Card>
            <h2 className="text-base font-semibold">Your review</h2>
            {reviewState.status === "Hidden" ? (
              <p className="mt-1 text-sm text-muted">Our team took this review down, so others cannot see it. Report a problem below if you think that was a mistake.</p>
            ) : null}
            <div className="mt-3">
              <ReviewCard review={reviewState.review} />
            </div>
          </Card>
        ) : reviewState?.canReview ? (
          <Card>
            <h2 className="text-base font-semibold">Review this job</h2>
            <div className="mt-3">
              <ReviewForm bookingId={booking.id} />
            </div>
          </Card>
        ) : null}
        {booking.status !== "PaymentPending" && booking.status !== "Expired" ? (
          <Card>
            <h2 className="text-base font-semibold">Something went wrong?</h2>
            <p className="mt-1 text-sm text-muted">Tell our support team. They read every report and answer by email and on this site.</p>
            <div className="mt-3 flex flex-wrap gap-3">
              <ButtonLink href={`/support/new?booking=${booking.id}`} variant="secondary">
                Report a problem
              </ButtonLink>
            </div>
          </Card>
        ) : null}
        {booking.canCancel ? (
          <Card>
            <h2 className="text-base font-semibold">Need to cancel?</h2>
            <div className="mt-3">
              <CancelBookingForm
                bookingId={booking.id}
                returnTo={path}
                reasonRequired={false}
                note={
                  booking.paymentStatus !== "Paid"
                    ? "Nothing has been charged."
                    : booking.cancelRefunds
                      ? "You will be refunded in full."
                      : "It is too close to the start time for a refund."
                }
              />
            </div>
          </Card>
        ) : null}
      </div>
    </Page>
  );
}
