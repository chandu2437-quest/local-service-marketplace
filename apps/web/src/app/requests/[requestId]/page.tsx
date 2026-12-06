import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { formatDuration } from "@/business-objects/provider";
import {
  formatBudget,
  formatDate,
  formatDeadline,
  offerStatusLabel,
  offerStatusTone,
  requestExplanation,
  requestStatusLabel,
  requestStatusTone,
  sortOffers,
} from "@/business-objects/request";
import { BackLink, noticeText } from "@/components/business/shared";
import { OfferActions, WithdrawRequestButton } from "@/components/request/forms";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { getRequest, requireRequestsEnabled } from "@/managers/request-manager";

export const metadata: Metadata = { title: "Your request" };

const notices = {
  posted: "Your request is published.",
  withdrawn: "The request was withdrawn.",
  declined: "You declined that offer.",
  released: "The offer is no longer accepted. You can choose another one.",
};

export default function RequestPage(props: PageProps<"/requests/[requestId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your request" />}>
      <RequestDetails {...props} />
    </Suspense>
  );
}

async function RequestDetails({ params, searchParams }: PageProps<"/requests/[requestId]">) {
  await requireRequestsEnabled();
  const [{ requestId }, query] = await Promise.all([params, searchParams]);
  const request = await getRequest(requestId, `/requests/${requestId}`);
  if (!request) notFound();
  const notice = noticeText(notices, query.notice);
  const budget = formatBudget(request.budgetMin, request.budgetMax, request.currency);
  const offers = sortOffers(request.offers);
  const choosing = request.status === "OffersReceived";

  return (
    <Page title={`${request.categoryName} request`}>
      <BackLink href="/account/requests">Your requests</BackLink>
      <div className="grid max-w-3xl gap-4">
        {notice ? <Notice>{notice}</Notice> : null}
        <Card className="grid gap-4">
          <div className="flex flex-wrap items-center gap-2">
            <StatusBadge status={requestStatusLabel(request.status)} tone={requestStatusTone(request.status)} />
            <p className="text-sm">{requestExplanation(request)}</p>
          </div>
          <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
            <dt className="text-muted">Reference</dt>
            <dd className="font-medium">{request.reference}</dd>
            <dt className="text-muted">What you need</dt>
            <dd className="whitespace-pre-line">{request.description}</dd>
            <dt className="text-muted">Where</dt>
            <dd>
              {request.city}, {request.region} {request.postalCode}
            </dd>
            {request.preferredDate ? (
              <>
                <dt className="text-muted">Preferred day</dt>
                <dd>{formatDate(request.preferredDate)}</dd>
              </>
            ) : null}
            {budget ? (
              <>
                <dt className="text-muted">Budget</dt>
                <dd>{budget}</dd>
              </>
            ) : null}
            {request.canWithdraw ? (
              <>
                <dt className="text-muted">Open until</dt>
                <dd>{formatDeadline(request.expiresAtUtc)}</dd>
              </>
            ) : null}
          </dl>
          {request.canWithdraw ? <WithdrawRequestButton requestId={request.id} /> : null}
          {request.status === "Expired" || request.status === "Withdrawn" ? (
            <div>
              <ButtonLink href="/requests/new" variant="secondary">
                Post a new request
              </ButtonLink>
            </div>
          ) : null}
        </Card>

        <section aria-labelledby="offers-heading" className="grid gap-3">
          <h2 id="offers-heading" className="text-lg font-semibold">
            Offers
          </h2>
          {offers.length === 0 ? (
            <p className="text-sm text-muted">No offers yet.</p>
          ) : (
            <ul aria-label="Offers" className="grid gap-3">
              {offers.map((offer) => (
                <li key={offer.id}>
                  <Card className="grid gap-3">
                    <div className="flex flex-wrap items-start justify-between gap-3">
                      <div>
                        <h3 className="text-base font-semibold">
                          {offer.providerSlug ? (
                            <Link href={`/provider/${offer.providerSlug}`} className="underline decoration-border underline-offset-4 hover:decoration-primary">
                              {offer.providerName}
                            </Link>
                          ) : (
                            offer.providerName
                          )}
                        </h3>
                        <p className="text-sm text-muted">
                          {offer.serviceName} · about {formatDuration(offer.durationMinutes)}
                        </p>
                      </div>
                      <div className="text-right">
                        <p className="text-xl font-semibold">
                          <Price amount={offer.amount} currency={offer.currency} />
                        </p>
                        <StatusBadge status={offerStatusLabel(offer.status)} tone={offerStatusTone(offer.status)} />
                      </div>
                    </div>
                    <dl className="grid gap-2 text-sm">
                      <div>
                        <dt className="text-muted">Included</dt>
                        <dd className="whitespace-pre-line">{offer.included}</dd>
                      </div>
                      {offer.exclusions ? (
                        <div>
                          <dt className="text-muted">Not included</dt>
                          <dd className="whitespace-pre-line">{offer.exclusions}</dd>
                        </div>
                      ) : null}
                      {offer.status === "Sent" || offer.status === "Accepted" ? (
                        <div>
                          <dt className="text-muted">Valid until</dt>
                          <dd>{formatDeadline(offer.validUntilUtc)}</dd>
                        </div>
                      ) : null}
                    </dl>
                    {offer.status === "Sent" && choosing ? <OfferActions requestId={request.id} offerId={offer.id} subject={offer.providerName} mode="choose" /> : null}
                    {offer.status === "Accepted" && request.status === "Accepted" && offer.quoteId ? (
                      <div className="flex flex-wrap items-start gap-3">
                        <ButtonLink href={`/checkout/${offer.quoteId}`}>Choose a time and pay</ButtonLink>
                        <OfferActions requestId={request.id} offerId={offer.id} subject={offer.providerName} mode="release" />
                      </div>
                    ) : null}
                  </Card>
                </li>
              ))}
            </ul>
          )}
          {request.status === "Booked" ? (
            <p className="text-sm">
              <Link href="/account/bookings" className="font-medium text-primary underline">
                See your booking
              </Link>
            </p>
          ) : null}
        </section>
      </div>
    </Page>
  );
}
