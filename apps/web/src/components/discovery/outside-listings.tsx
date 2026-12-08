import Link from "next/link";
import { brandName } from "@/business-objects/brand";
import { formatOutsideRating, phoneHref } from "@/business-objects/discovery";
import { StatusBadge } from "@/components/ui/status-badge";
import { listOutsideListings } from "@/managers/discovery-manager";

const link = "inline-flex min-h-11 items-center font-medium text-primary underline underline-offset-4";

/**
 * Businesses that have not joined, from an outside source. Kept visibly apart from our own
 * providers and credited to the source: we have not checked them and they cannot be booked here.
 * Renders nothing when there are none.
 */
export async function OutsideListings({ categorySlug, categoryName, postalCode }: { categorySlug: string; categoryName: string; postalCode: string }) {
  const result = await listOutsideListings(categorySlug, postalCode);
  if (!result) return null;

  return (
    <section aria-labelledby="outside-heading" className="mt-10 rounded-2xl border border-dashed border-border bg-surface p-4 md:p-6">
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="outside-heading" className="text-lg font-semibold">
          More {categoryName.toLowerCase()} businesses near {result.place.city}
        </h2>
        <StatusBadge status={`Not yet on ${brandName}`} tone="neutral" />
        {result.isSample ? <StatusBadge status="Sample data" tone="attention" /> : null}
      </div>
      <p className="mt-1 text-sm text-muted">
        These details come from <span translate="no">{result.sourceName}</span>, not from the businesses themselves. We have not checked them, and you
        cannot book or pay for them here yet.
      </p>
      <ul className="mt-4 grid gap-3 md:grid-cols-2">
        {result.listings.map((listing) => {
          const rating = formatOutsideRating(listing.rating, listing.ratingCount);
          const tel = phoneHref(listing.phone);
          return (
            <li key={listing.externalId} className="grid content-start gap-1 rounded-xl border border-border bg-background p-4">
              <h3 className="text-base font-semibold">{listing.name}</h3>
              {listing.address ? <p className="text-sm text-muted">{listing.address}</p> : null}
              <p className="text-sm">{rating ?? "No rating yet"}</p>
              <div className="flex flex-wrap gap-x-5">
                {tel ? (
                  <a href={tel} className={link} aria-label={`Call ${listing.name} on ${listing.phone}`}>
                    {listing.phone}
                  </a>
                ) : null}
                {listing.websiteUrl ? (
                  <a href={listing.websiteUrl} className={link} rel="noopener noreferrer nofollow" aria-label={`Website of ${listing.name}`}>
                    Website
                  </a>
                ) : null}
                {listing.sourceUrl ? (
                  <a href={listing.sourceUrl} className={link} rel="noopener noreferrer nofollow" aria-label={`${listing.name} on ${result.sourceName}`}>
                    View on <span translate="no" className="ml-1">{result.sourceName}</span>
                  </a>
                ) : null}
              </div>
            </li>
          );
        })}
      </ul>
      <p className="mt-4 text-sm text-muted">
        Is one of these yours?{" "}
        <Link href="/business" className="font-medium text-primary underline underline-offset-4">
          List your business
        </Link>{" "}
        to add your prices and take bookings.
      </p>
    </section>
  );
}
