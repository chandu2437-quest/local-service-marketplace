import Link from "next/link";
import { discoveryParam, formatDistance, type ServiceOffer } from "@/business-objects/discovery";
import { formatDuration } from "@/business-objects/provider";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Price } from "@/components/ui/price";
import { StatusBadge } from "@/components/ui/status-badge";

/** One provider's offer for the job being searched: who, how far, what is included and the total. */
export function OfferCard({ offer, priceHref, selectable }: { offer: ServiceOffer; priceHref: string; selectable: boolean }) {
  const provider = offer.provider;
  return (
    <Card className="grid gap-3 md:grid-cols-[1fr_auto] md:gap-6">
      <div className="grid gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <h3 className="text-base font-semibold">
            <Link href={`/provider/${provider.slug}`} className="underline decoration-border underline-offset-4 hover:decoration-primary">
              {provider.displayName}
            </Link>
          </h3>
          {provider.isVerified ? <StatusBadge status="Verified" tone="positive" /> : null}
          <StatusBadge status={provider.typeName} tone="neutral" />
        </div>
        <p className="text-sm text-muted">
          {provider.city}, {provider.region} · {formatDistance(provider.distanceMeters)}
        </p>
        {provider.insideServiceArea ? null : (
          <p className="text-sm text-attention">Just outside this provider&apos;s usual area. Ask them before you book.</p>
        )}
        <p className="text-sm">
          <span className="font-medium">{offer.name}</span> · About {formatDuration(offer.durationMinutes)}
        </p>
        {offer.description ? <p className="line-clamp-2 text-sm text-muted">{offer.description}</p> : null}
        {selectable ? (
          <label className="flex min-h-11 cursor-pointer items-center gap-3 text-sm font-medium">
            <input type="checkbox" name={discoveryParam.service} value={offer.serviceId} className="size-5 shrink-0 accent-primary" />
            <span>Compare {provider.displayName}</span>
          </label>
        ) : null}
      </div>
      <div className="flex flex-col items-start gap-2 md:items-end">
        {offer.price ? (
          <p className="text-2xl font-semibold">
            <Price amount={offer.price.total} currency={offer.price.currency} />
            <span className="ml-1 text-sm font-normal text-muted">total</span>
          </p>
        ) : (
          <p className="text-base font-semibold">Quote required</p>
        )}
        {offer.price ? <ButtonLink href={priceHref}>See price details</ButtonLink> : null}
        <ButtonLink href={`/provider/${provider.slug}`} variant="secondary">
          View storefront
        </ButtonLink>
      </div>
    </Card>
  );
}
