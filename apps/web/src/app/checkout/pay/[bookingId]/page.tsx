import type { Metadata } from "next";
import { notFound, redirect } from "next/navigation";
import { Suspense } from "react";
import { formatWhen, minutesLeft, timeZoneLabel } from "@/business-objects/booking";
import { first } from "@/business-objects/discovery";
import { SandboxPayForms } from "@/components/booking/forms";
import { buttonClass } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { FormError } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { PageSkeleton } from "@/components/ui/skeleton";
import { getBooking, getPaymentPage } from "@/managers/booking-manager";

export const metadata: Metadata = { title: "Pay" };

export default function PayPage(props: PageProps<"/checkout/pay/[bookingId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your booking" />}>
      <Pay {...props} />
    </Suspense>
  );
}

async function Pay({ params, searchParams }: PageProps<"/checkout/pay/[bookingId]">) {
  const [{ bookingId }, query] = await Promise.all([params, searchParams]);
  const booking = await getBooking(bookingId, `/checkout/pay/${bookingId}`);
  if (!booking) notFound();
  // Paid, expired or cancelled: there is nothing left to pay here.
  if (booking.status !== "PaymentPending" || !booking.paymentDueAtUtc) redirect(`/bookings/${booking.id}`);
  const left = minutesLeft(booking.paymentDueAtUtc, new Date());
  const payment = await getPaymentPage(bookingId, `/checkout/pay/${bookingId}`);

  return (
    <Page title="Pay for your booking" intro={`${booking.serviceName} with ${booking.providerName}.`}>
      <ol aria-label="Checkout steps" className="mb-6 flex flex-wrap gap-x-4 gap-y-1 text-sm">
        <li className="text-muted">1. Service and price</li>
        <li className="text-muted">2. Time and address</li>
        <li aria-current="step" className="font-semibold">
          3. Pay
        </li>
      </ol>
      <Card className="grid max-w-xl gap-4">
        {first(query.declined) ? <FormError message="That payment was declined. Nothing was charged. You can try again." /> : null}
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
          <dt className="text-muted">When</dt>
          <dd className="font-medium">
            {formatWhen(booking.startUtc, booking.timeZoneId)} ({timeZoneLabel(booking.timeZoneId)})
          </dd>
          <dt className="text-muted">Reference</dt>
          <dd className="font-medium">{booking.reference}</dd>
          <dt className="text-muted">Total</dt>
          <dd className="text-lg font-semibold">
            <Price amount={booking.total} currency={booking.currency} />
          </dd>
        </dl>
        <p role="status" className="rounded-lg border border-attention/30 bg-attention-surface px-4 py-3 text-sm text-attention">
          Your time is reserved for {left === 1 ? "1 more minute" : `${left} more minutes`}. Pay before then to keep it.
        </p>
        {payment.url ? (
          <div>
            <a href={payment.url} className={buttonClass("primary")}>
              Continue to secure payment
            </a>
            <p className="mt-2 text-sm text-muted">
              You pay on our payment partner&apos;s page and come back here afterwards. Your card details are never shared with us.
            </p>
          </div>
        ) : payment.processor === "Sandbox" ? (
          <div className="rounded-lg border border-dashed border-border px-4 py-3">
            <h2 className="text-base font-semibold">Sandbox payment</h2>
            <p className="mt-1 text-sm text-muted">
              This preview takes no real payments and asks for no card details. Choose an outcome to see what happens next.
            </p>
            <div className="mt-3">
              <SandboxPayForms bookingId={booking.id} />
            </div>
          </div>
        ) : (
          <FormError message="The payment page for this booking has closed. If you have already paid, your booking will update shortly; otherwise book again from a fresh price." />
        )}
      </Card>
    </Page>
  );
}
