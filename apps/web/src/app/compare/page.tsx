import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import {
  compareSelection,
  first,
  formatDistance,
  formatPlace,
  maxCompare,
  scopeQuery,
  scopeValuesFromParams,
  type ServiceComparison,
  type ServiceOffer,
} from "@/business-objects/discovery";
import { formatDuration } from "@/business-objects/provider";
import { buildScopeInputs } from "@/business-objects/scope-inputs";
import { LocationForm } from "@/components/discovery/location-form";
import { ButtonLink } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState, ErrorState } from "@/components/ui/states";
import { ApiError } from "@/external-services/marketplace-api";
import { getCategoryDetails } from "@/managers/catalog-manager";
import { compareServices, getLocation } from "@/managers/discovery-manager";

export const metadata: Metadata = { title: "Compare providers" };

export default function ComparePage(props: PageProps<"/compare">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the comparison" />}>
      <Comparison {...props} />
    </Suspense>
  );
}

async function Comparison({ searchParams }: PageProps<"/compare">) {
  const query = await searchParams;
  const categorySlug = first(query.category);
  const [details, location] = await Promise.all([categorySlug ? getCategoryDetails(categorySlug) : null, getLocation()]);
  const fields = details?.currentSchema?.inputSchema.fields ?? [];
  const values = scopeValuesFromParams(fields, query);
  const picked = compareSelection(query);
  const back = details ? `/services/${details.category.slug}?${scopeQuery(values)}` : "/";
  const backLink = <ButtonLink href={back}>Back to results</ButtonLink>;

  if (!details || picked.length === 0)
    return (
      <Page title="Compare providers">
        <EmptyState title="Nothing to compare yet" description={`Tick up to ${maxCompare} providers in the results, then choose Compare selected.`} action={backLink} />
      </Page>
    );
  if (picked.length > maxCompare)
    return (
      <Page title="Compare providers">
        <EmptyState title={`Compare up to ${maxCompare} at a time`} description="Go back and untick some providers." action={backLink} />
      </Page>
    );
  if (!location)
    return (
      <Page title="Compare providers" intro="Tell us where the job is first.">
        <LocationForm next={`/compare?${scopeQuery(values, { category: categorySlug, s: picked })}`} />
      </Page>
    );

  const { inputs, errors } = buildScopeInputs(fields, values);
  let comparison: ServiceComparison;
  try {
    if (Object.keys(errors).length > 0) throw new ApiError(422, "request.invalid", "Some answers about your job are not valid.");
    comparison = await compareServices(picked, location.postalCode, inputs);
  } catch (error) {
    const known = error instanceof ApiError && (error.status === 422 || error.status === 404 || error.status === 409);
    return (
      <Page title="Compare providers">
        <ErrorState
          title="We couldn't compare these providers"
          description={
            known
              ? (Object.values((error as ApiError).fieldErrors ?? {}).flat()[0] ?? (error as ApiError).message)
              : "Something went wrong. Please try again."
          }
          action={backLink}
        />
      </Page>
    );
  }

  const offers = comparison.offers;
  const priceHref = (offer: ServiceOffer) => `/quote?${scopeQuery(values, { service: offer.serviceId })}`;
  const rows: { label: string; cell: (offer: ServiceOffer) => React.ReactNode }[] = [
    {
      label: "Total price",
      cell: (offer) =>
        offer.price ? <Price amount={offer.price.total} currency={offer.price.currency} className="text-lg font-semibold" /> : "Quote required",
    },
    {
      label: "How the price is made up",
      cell: (offer) =>
        offer.price ? (
          <ul className="grid gap-1">
            {offer.price.lines.map((line) => (
              <li key={line.code} className="flex justify-between gap-3">
                <span>{line.label}</span>
                <Price amount={line.amount} currency={offer.price!.currency} />
              </li>
            ))}
          </ul>
        ) : (
          "The provider prices this job individually."
        ),
    },
    { label: "Service", cell: (offer) => offer.name },
    { label: "What is included", cell: (offer) => offer.description || "Not stated" },
    { label: "Time needed", cell: (offer) => `About ${formatDuration(offer.durationMinutes)}` },
    {
      label: "Optional extras",
      cell: (offer) =>
        offer.addOns.length === 0 ? (
          "None"
        ) : (
          <ul className="grid gap-1">
            {offer.addOns.map((addOn) => (
              <li key={addOn.key} className="flex justify-between gap-3">
                <span>{addOn.label}</span>
                <span>
                  + <Price amount={addOn.amount} currency={comparison.currency} />
                </span>
              </li>
            ))}
          </ul>
        ),
    },
    { label: "Provider", cell: (offer) => `${offer.provider.typeName}${offer.provider.isVerified ? ", verified" : ""}` },
    {
      label: "Distance",
      cell: (offer) =>
        `${formatDistance(offer.provider.distanceMeters)}${offer.provider.insideServiceArea ? "" : " (just outside their usual area)"}`,
    },
  ];

  return (
    <Page
      title="Compare providers"
      intro={`${comparison.scope.categoryName} in ${formatPlace(comparison.place)}. Every column is priced for the same job.`}
    >
      <div className="grid gap-6">
        <p className="text-sm">
          <span className="font-medium">Your job:</span>{" "}
          {comparison.scope.answers.map((answer) => `${answer.label}: ${answer.displayValue}`).join(" · ")}.{" "}
          <Link href={back} className="font-medium text-primary underline">
            Change answers
          </Link>
        </p>

        {/* Scrolls sideways on small screens; the attribute names stay in view. */}
        <div role="region" aria-label="Comparison table" tabIndex={0} className="overflow-x-auto rounded-xl border border-border bg-background">
          <table className="border-collapse text-left text-sm">
            <caption className="sr-only">Providers side by side for the same job</caption>
            <thead>
              <tr className="border-b border-border">
                <th scope="col" className="sticky left-0 z-10 w-28 min-w-28 bg-surface px-3 py-3 font-semibold md:w-44 md:min-w-44 md:px-4">
                  <span className="sr-only">Attribute</span>
                </th>
                {offers.map((offer) => (
                  <th key={offer.serviceId} scope="col" className="w-56 min-w-56 px-3 py-3 align-top text-base font-semibold md:w-72 md:min-w-72 md:px-4">
                    <Link href={`/provider/${offer.provider.slug}`} className="underline decoration-border underline-offset-4">
                      {offer.provider.displayName}
                    </Link>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <tr key={row.label} className="border-b border-border">
                  <th scope="row" className="sticky left-0 z-10 w-28 min-w-28 bg-surface px-3 py-3 align-top font-medium md:w-44 md:min-w-44 md:px-4">
                    {row.label}
                  </th>
                  {offers.map((offer) => (
                    <td key={offer.serviceId} className="w-56 min-w-56 px-3 py-3 align-top md:w-72 md:min-w-72 md:px-4">
                      {row.cell(offer)}
                    </td>
                  ))}
                </tr>
              ))}
              <tr>
                <th scope="row" className="sticky left-0 z-10 w-28 min-w-28 bg-surface px-3 py-3 align-top font-medium md:w-44 md:min-w-44 md:px-4">
                  Next step
                </th>
                {offers.map((offer) => (
                  <td key={offer.serviceId} className="w-56 min-w-56 px-3 py-3 align-top md:w-72 md:min-w-72 md:px-4">
                    {offer.price ? (
                      <ButtonLink href={priceHref(offer)} aria-label={`See price details for ${offer.provider.displayName}`}>
                        See price details
                      </ButtonLink>
                    ) : (
                      <ButtonLink href={`/provider/${offer.provider.slug}`} variant="secondary">
                        View storefront
                      </ButtonLink>
                    )}
                  </td>
                ))}
              </tr>
            </tbody>
          </table>
        </div>
        <p className="text-sm text-muted">
          Totals are estimates for the answers above until you save one as a quote. Tax, if any, is added at checkout.
        </p>
        <div>{backLink}</div>
      </div>
    </Page>
  );
}
