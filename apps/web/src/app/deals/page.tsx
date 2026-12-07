import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { formatDayIn } from "@/business-objects/growth";
import { staffTimeZone } from "@/business-objects/operations";
import { ButtonLink } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { getLocation } from "@/managers/discovery-manager";
import { dealsEnabled, listLocalDeals } from "@/managers/growth-manager";

export const metadata: Metadata = { title: "Deals near you", description: "Limited-time prices from local providers." };

export default function LocalDealsPage() {
  return (
    <Page icon="sparkles" tone="amber" title="Deals near you" intro="Limited-time prices from providers that serve your area.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading deals">
            <Skeleton className="h-40" />
          </LoadingRegion>
        }
      >
        <LocalDeals />
      </Suspense>
    </Page>
  );
}

async function LocalDeals() {
  const location = await getLocation();
  if (!dealsEnabled()) notFound();
  if (!location)
    return (
      <EmptyState
        title="Where do you need the service?"
        description="Tell us your ZIP code or city to see the deals near you."
        action={<ButtonLink href="/location?next=/deals">Choose your location</ButtonLink>}
      />
    );
  const { deals } = await listLocalDeals(location.postalCode);
  return (
    <div className="grid gap-4">
      <p className="text-sm text-muted">
        Showing deals for {location.city}, {location.region} {location.postalCode}.{" "}
        <Link href="/location?next=/deals" className="font-medium text-primary underline">
          Change location
        </Link>
      </p>
      {deals.length === 0 ? (
        <EmptyState title="No deals near you right now" description="Providers add deals from time to time. You can still compare regular prices." action={<ButtonLink href="/">Browse services</ButtonLink>} />
      ) : (
        <ul className="grid gap-4 md:grid-cols-2">
          {deals.map((deal) => (
            <li key={deal.id} className="flex flex-col gap-2 rounded-xl border border-border bg-background p-4">
              <div className="flex flex-wrap items-center gap-2">
                <StatusBadge status={`${deal.percentOff}% off`} tone="attention" />
                {deal.providerIsVerified ? <StatusBadge status="Verified" tone="positive" /> : null}
              </div>
              <h2 className="text-base font-semibold">
                {deal.title}: {deal.serviceName}
              </h2>
              <p className="text-sm">
                <Link href={`/provider/${deal.providerSlug}`} className="font-medium text-primary underline">
                  {deal.providerName}
                </Link>
                , {deal.city}, {deal.region}
              </p>
              <p className="text-sm text-muted">
                {deal.fromAmount !== null ? (
                  <>
                    From <Price amount={deal.fromAmount} currency={deal.currency} /> with the deal.{" "}
                  </>
                ) : null}
                Ends {formatDayIn(deal.endsAtUtc, staffTimeZone)}.
              </p>
              <div className="mt-auto pt-2">
                <ButtonLink href={`/quote?service=${deal.serviceId}`} variant="secondary" aria-label={`Get a price for ${deal.serviceName} from ${deal.providerName}`}>
                  Get a price
                </ButtonLink>
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
