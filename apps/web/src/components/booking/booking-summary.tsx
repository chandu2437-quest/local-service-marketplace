import { bookingStatusLabel, bookingStatusTone, formatWhen, paymentSentence, timeZoneLabel, type Booking } from "@/business-objects/booking";
import { formatDuration } from "@/business-objects/provider";
import { Price } from "@/components/ui/price";
import { StatusBadge } from "@/components/ui/status-badge";

export function BookingStatusBadge({ booking }: { booking: Pick<Booking, "status"> }) {
  return <StatusBadge status={bookingStatusLabel(booking.status)} tone={bookingStatusTone(booking.status)} />;
}

/** The facts of a booking, the same for the consumer and the provider. The address appears only when the API sent it. */
export function BookingFacts({ booking, withProvider = true }: { booking: Booking; withProvider?: boolean }) {
  const address = booking.address;
  const money = paymentSentence(booking);
  return (
    <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
      <dt className="text-muted">Service</dt>
      <dd className="font-medium">
        {booking.serviceName}
        {withProvider ? ` with ${booking.providerName}` : ""}
      </dd>
      <dt className="text-muted">When</dt>
      <dd className="font-medium">
        {formatWhen(booking.startUtc, booking.timeZoneId)} ({timeZoneLabel(booking.timeZoneId)}), about {formatDuration(booking.durationMinutes)}
      </dd>
      <dt className="text-muted">Where</dt>
      <dd className="font-medium">
        {address ? (
          <>
            {address.line1}
            {address.line2 ? `, ${address.line2}` : ""}, {address.city}, {address.region} {address.postalCode}
          </>
        ) : (
          <span className="font-normal text-muted">Shown once the booking is paid and confirmed.</span>
        )}
      </dd>
      {booking.accessInstructions ? (
        <>
          <dt className="text-muted">Access</dt>
          <dd className="font-medium">{booking.accessInstructions}</dd>
        </>
      ) : null}
      <dt className="text-muted">Total</dt>
      <dd className="font-medium">
        <Price amount={booking.total} currency={booking.currency} />
        {money ? <span className="font-normal text-muted"> · {money}</span> : null}
      </dd>
      {booking.cancellationReason ? (
        <>
          <dt className="text-muted">Cancelled because</dt>
          <dd className="font-medium">{booking.cancellationReason}</dd>
        </>
      ) : null}
    </dl>
  );
}
