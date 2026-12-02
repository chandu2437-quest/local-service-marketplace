import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { formatPlace, quoteReference, validFor } from "@/business-objects/discovery";
import { formatDuration } from "@/business-objects/provider";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { PriceBreakdownTable } from "@/components/ui/price-breakdown";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { getQuote } from "@/managers/discovery-manager";

export const metadata: Metadata = { title: "Saved price" };

export default function QuotePage(props: PageProps<"/quotes/[quoteId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the saved price" />}>
      <SavedQuote {...props} />
    </Suspense>
  );
}

async function SavedQuote({ params }: PageProps<"/quotes/[quoteId]">) {
  const quote = await getQuote((await params).quoteId);
  if (!quote) notFound();
  const storefront = quote.providerSlug ? `/provider/${quote.providerSlug}` : null;
  const addOnLines = new Set(quote.addOns.map((key) => `addOn:${key}`));
  const extras = quote.lines.filter((line) => addOnLines.has(line.code)).map((line) => line.label);

  return (
    <Page title={`${quote.serviceName} by ${quote.providerName}`} intro={`${quote.categoryName} in ${formatPlace(quote.place)}.`}>
      <div className="grid gap-6 lg:grid-cols-2 lg:items-start">
        <div className="grid gap-4">
          <div className="flex flex-wrap items-center gap-2">
            {quote.isExpired ? <StatusBadge status="Expired" tone="attention" /> : <StatusBadge status="Price saved" tone="positive" />}
            <span className="text-sm text-muted">Reference {quoteReference(quote.id)}</span>
          </div>
          {quote.isExpired ? (
            <p role="status" className="rounded-lg border border-attention/30 bg-attention-surface px-4 py-3 text-sm text-attention">
              This saved price has expired. Prices may have changed since, so ask for a fresh one.
            </p>
          ) : (
            <p role="status" className="rounded-lg border border-positive/30 bg-positive-surface px-4 py-3 text-sm text-positive">
              This price is held for the next {validFor(quote.expiresAtUtc, new Date())}. It will not change in that time.
            </p>
          )}
          <Card>
            <h2 className="text-lg font-semibold">Your job</h2>
            <dl className="mt-3 grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
              {quote.scope.map((answer) => (
                <div key={answer.key} className="contents">
                  <dt className="text-muted">{answer.label}</dt>
                  <dd className="font-medium">{answer.displayValue}</dd>
                </div>
              ))}
              {extras.length > 0 ? (
                <div className="contents">
                  <dt className="text-muted">Extras</dt>
                  <dd className="font-medium">{extras.join(", ")}</dd>
                </div>
              ) : null}
              <div className="contents">
                <dt className="text-muted">Time needed</dt>
                <dd className="font-medium">About {formatDuration(quote.durationMinutes)}</dd>
              </div>
            </dl>
          </Card>
        </div>

        <div className="grid gap-4">
          <PriceBreakdownTable caption="Saved price" lines={quote.lines} total={quote.total} currency={quote.currency}>
            <p className="border-t border-border px-4 py-3 text-sm text-muted">
              {quote.taxAmount === null ? "Tax, if any, is added at checkout." : "Tax is included in the total."}
            </p>
          </PriceBreakdownTable>
          <p className="text-sm text-muted">Online booking is coming soon. Keep this page&apos;s address to come back to your saved price.</p>
          <div className="flex flex-wrap gap-3">
            {quote.isExpired ? <ButtonLink href={`/quote?service=${quote.serviceId}`}>Get a fresh price</ButtonLink> : null}
            {storefront ? (
              <ButtonLink href={storefront} variant="secondary">
                View storefront
              </ButtonLink>
            ) : null}
          </div>
        </div>
      </div>
    </Page>
  );
}
