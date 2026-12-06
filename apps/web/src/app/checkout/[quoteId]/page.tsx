import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { addDays, formatDay, formatTime, isCalendarDate, timeZoneLabel } from "@/business-objects/booking";
import { first, formatPlace } from "@/business-objects/discovery";
import { formatDuration } from "@/business-objects/provider";
import { CheckoutForm, type SlotDayChoice } from "@/components/booking/forms";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { PriceBreakdownTable } from "@/components/ui/price-breakdown";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { requireUser } from "@/managers/auth-manager";
import { getSlots } from "@/managers/booking-manager";
import { getQuote } from "@/managers/discovery-manager";

export const metadata: Metadata = { title: "Book" };

const daysShown = 5;

export default function CheckoutPage(props: PageProps<"/checkout/[quoteId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading available times" />}>
      <Checkout {...props} />
    </Suspense>
  );
}

async function Checkout({ params, searchParams }: PageProps<"/checkout/[quoteId]">) {
  const [{ quoteId }, query] = await Promise.all([params, searchParams]);
  const path = `/checkout/${quoteId}`;
  await requireUser(path);
  const quote = await getQuote(quoteId);
  if (!quote) notFound();
  const title = `Book ${quote.serviceName}`;

  if (quote.isExpired)
    return (
      <Page title={title}>
        <EmptyState
          title={quote.fromOffer ? "This offer has run out" : "This saved price has expired"}
          description={quote.fromOffer ? "The provider's offer was valid for a limited time. Your request shows your other offers." : "Prices may have changed since. Get a fresh price to book."}
          action={
            quote.fromOffer ? <ButtonLink href="/account/requests">Your requests</ButtonLink> : <ButtonLink href={`/quote?service=${quote.serviceId}`}>Get a fresh price</ButtonLink>
          }
        />
      </Page>
    );

  const from = isCalendarDate(first(query.from)) ? first(query.from) : undefined;
  const availability = await getSlots(quote.serviceId, from, daysShown, quote.fromOffer ? { quoteId, returnTo: path } : undefined);
  const firstDay = availability.days[0]?.date;
  const days: SlotDayChoice[] = availability.days.map((day) => ({
    date: day.date,
    label: formatDay(day.date),
    slots: day.slots.map((slot) => ({ startUtc: slot.startUtc, label: formatTime(slot.startUtc, availability.timeZoneId) })),
  }));

  return (
    <Page title={title} intro={`With ${quote.providerName}, in ${formatPlace(quote.place)}. About ${formatDuration(quote.durationMinutes)}.`}>
      <ol aria-label="Checkout steps" className="mb-6 flex flex-wrap gap-x-4 gap-y-1 text-sm">
        <li className="text-muted">1. Service and price</li>
        <li aria-current="step" className="font-semibold">
          2. Time and address
        </li>
        <li className="text-muted">3. Pay</li>
      </ol>
      <div className="grid gap-8 lg:grid-cols-[1fr_22rem] lg:items-start">
        <Card>
          {availability.bookable ? (
            <>
              <CheckoutForm
                // A new key whenever the page is loaded; the form keeps it across its own retries.
                key={firstDay}
                quoteId={quote.id}
                idempotencyKey={crypto.randomUUID()}
                days={days}
                place={quote.place}
                timeZoneName={timeZoneLabel(availability.timeZoneId)}
              />
              {firstDay ? (
                <nav aria-label="More dates" className="mt-6 flex flex-wrap gap-3 border-t border-border pt-4">
                  {from ? (
                    <ButtonLink href={`${path}?from=${addDays(firstDay, -daysShown)}`} variant="secondary">
                      Earlier dates
                    </ButtonLink>
                  ) : null}
                  <ButtonLink href={`${path}?from=${addDays(firstDay, daysShown)}`} variant="secondary">
                    Later dates
                  </ButtonLink>
                </nav>
              ) : null}
            </>
          ) : (
            <EmptyState
              title="This service cannot be booked online yet"
              description={availability.notBookableReason ?? undefined}
              action={quote.providerSlug ? <ButtonLink href={`/provider/${quote.providerSlug}`}>View storefront</ButtonLink> : undefined}
            />
          )}
        </Card>
        <PriceBreakdownTable caption="Your saved price" lines={quote.lines} total={quote.total} currency={quote.currency}>
          <p className="border-t border-border px-4 py-3 text-sm text-muted">
            {quote.scope.map((answer) => `${answer.label}: ${answer.displayValue}`).join(" · ")}
          </p>
        </PriceBreakdownTable>
      </div>
    </Page>
  );
}
