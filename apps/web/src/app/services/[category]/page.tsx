import type { Metadata } from "next";
import Form from "next/form";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import {
  discoveryParam,
  first,
  formatPlace,
  maxCompare,
  maxPriceFromParam,
  offerCountLabel,
  scopeQuery,
  scopeValuesFromParams,
  sortFromParam,
  type ServiceSearch,
} from "@/business-objects/discovery";
import { toInt } from "@/business-objects/money";
import { buildScopeInputs, mapPreviewErrors } from "@/business-objects/scope-inputs";
import { CompareForm } from "@/components/discovery/compare-form";
import { LocationForm } from "@/components/discovery/location-form";
import { OfferCard } from "@/components/discovery/offer-card";
import { OutsideListings } from "@/components/discovery/outside-listings";
import { ScopeFields, ScopeHiddenInputs } from "@/components/discovery/scope-fields";
import { Button, ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { CheckboxField, ErrorSummary, SelectField, TextField } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState, ErrorState } from "@/components/ui/states";
import { ApiError } from "@/external-services/marketplace-api";
import { getCategoryDetails } from "@/managers/catalog-manager";
import { getLocation, searchServices } from "@/managers/discovery-manager";
import { listProviderTypes } from "@/managers/provider-manager";
import { requestsEnabled } from "@/managers/request-manager";

export async function generateMetadata({ params }: PageProps<"/services/[category]">): Promise<Metadata> {
  const details = await getCategoryDetails((await params).category).catch(() => null);
  return details ? { title: `${details.category.name} near you`, description: details.category.description } : { title: "Service not found" };
}

export default function CategoryResultsPage(props: PageProps<"/services/[category]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading providers" />}>
      <Results {...props} />
    </Suspense>
  );
}

async function Results({ params, searchParams }: PageProps<"/services/[category]">) {
  const [{ category: slug }, query] = await Promise.all([params, searchParams]);
  const [details, location, providerTypes] = await Promise.all([getCategoryDetails(slug), getLocation(), listProviderTypes()]);
  if (!details) notFound();
  const category = details.category;
  const path = `/services/${category.slug}`;

  if (category.status !== "Active" || !details.currentSchema)
    return (
      <Page title={category.name} intro={category.description}>
        <EmptyState
          title="Coming soon"
          description="Providers for this service are not on the marketplace yet. Check back soon."
          action={<ButtonLink href="/">See all services</ButtonLink>}
        />
        {location ? (
          <Suspense fallback={null}>
            <OutsideListings categorySlug={category.slug} categoryName={category.name} postalCode={location.postalCode} />
          </Suspense>
        ) : null}
      </Page>
    );

  const fields = details.currentSchema.inputSchema.fields ?? [];
  const values = scopeValuesFromParams(fields, query);
  const filters = {
    [discoveryParam.providerType]: first(query[discoveryParam.providerType]),
    [discoveryParam.maxPrice]: first(query[discoveryParam.maxPrice]).trim(),
    [discoveryParam.sort]: first(query[discoveryParam.sort]),
    [discoveryParam.nearby]: first(query[discoveryParam.nearby]),
  };
  const cursor = first(query[discoveryParam.cursor]);
  const self = (extra: Record<string, string> = {}) => `${path}?${scopeQuery(values, { ...filters, ...extra })}`;

  if (!location)
    return (
      <Page title={category.name} intro="Tell us where the job is, and we'll show who comes to you and what it costs.">
        <LocationForm next={self()} submitLabel="Show providers" />
      </Page>
    );

  const { inputs, errors } = buildScopeInputs(fields, values);
  const maxTotal = maxPriceFromParam(filters[discoveryParam.maxPrice]);
  let fieldErrors: Record<string, string[]> = { ...errors };
  if (maxTotal === null) fieldErrors[discoveryParam.maxPrice] = ["Enter a price in dollars, for example 120."];
  let summary: string[] = [];
  let result: ServiceSearch | null = null;
  let failed = false;
  if (Object.keys(fieldErrors).length === 0) {
    try {
      result = await searchServices({
        category: category.slug,
        location: location.postalCode,
        scope: inputs,
        providerType: filters[discoveryParam.providerType],
        maxTotal: maxTotal ?? undefined,
        sort: sortFromParam(filters[discoveryParam.sort]),
        nearby: filters[discoveryParam.nearby] !== "",
        cursor,
      });
    } catch (error) {
      if (error instanceof ApiError && error.fieldErrors) {
        const mapped = mapPreviewErrors(error.fieldErrors);
        fieldErrors = mapped.fieldErrors;
        summary = mapped.summary;
      } else failed = true;
    }
  }

  return (
    <Page title={category.name} intro={category.description}>
      <div className="grid gap-8 lg:grid-cols-[20rem_1fr] lg:items-start">
        <Card>
          <h2 className="text-lg font-semibold">Your job</h2>
          <p className="mt-1 text-sm text-muted">
            In {formatPlace(location)}.{" "}
            <Link href={`/location?next=${encodeURIComponent(self())}`} className="font-medium text-primary underline">
              Change location
            </Link>
          </p>
          {/* Remounted when the address changes, so the inputs always show the answers in use. */}
          <Form action={path} key={self()} className="mt-4 grid gap-4">
            <ErrorSummary messages={summary} />
            <ScopeFields fields={fields} values={values} errors={fieldErrors} />
            <fieldset className="grid gap-4 border-t border-border pt-4">
              <legend className="sr-only">Filter and sort</legend>
              <SelectField
                label="Provider type"
                name={discoveryParam.providerType}
                placeholder="Any"
                options={providerTypes.map((type) => ({ value: type.key, label: type.name }))}
                defaultValue={filters[discoveryParam.providerType]}
              />
              <TextField
                label="Highest total (optional)"
                name={discoveryParam.maxPrice}
                inputMode="decimal"
                hint="In dollars."
                defaultValue={filters[discoveryParam.maxPrice]}
                errors={fieldErrors[discoveryParam.maxPrice]}
              />
              <SelectField
                label="Sort by"
                name={discoveryParam.sort}
                options={[
                  { value: "price", label: "Total price, lowest first" },
                  { value: "distance", label: "Distance, nearest first" },
                ]}
                defaultValue={filters[discoveryParam.sort] === "distance" ? "distance" : "price"}
              />
              <CheckboxField
                label="Include providers just outside their usual area"
                name={discoveryParam.nearby}
                value="1"
                defaultChecked={filters[discoveryParam.nearby] !== ""}
              />
            </fieldset>
            <Button type="submit" className="justify-self-start">
              Update prices
            </Button>
          </Form>
        </Card>

        <section aria-labelledby="results-heading" className="grid gap-4">
          {failed ? (
            <ErrorState
              title="We couldn't load providers"
              description="Check your connection and try again."
              action={
                <ButtonLink href={self()} variant="secondary">
                  Try again
                </ButtonLink>
              }
            />
          ) : result ? (
            <ResultList result={result} values={values} categorySlug={category.slug} self={self} hasMore={cursor !== ""} />
          ) : (
            <>
              <h2 id="results-heading" className="text-lg font-semibold">
                Check your answers
              </h2>
              <p className="text-muted">Fix the highlighted answers, then choose Update prices to see providers and totals.</p>
            </>
          )}
        </section>
      </div>
      {/* Streams in after our own results, so a slow outside source never holds them up. */}
      <Suspense fallback={null}>
        <OutsideListings categorySlug={category.slug} categoryName={category.name} postalCode={location.postalCode} />
      </Suspense>
    </Page>
  );
}

function ResultList({
  result,
  values,
  categorySlug,
  self,
  hasMore,
}: {
  result: ServiceSearch;
  values: Record<string, string>;
  categorySlug: string;
  self: (extra?: Record<string, string>) => string;
  hasMore: boolean;
}) {
  const priceHref = (serviceId: string) => `/quote?${scopeQuery(values, { service: serviceId })}`;
  const outside = toInt(result.nearbyOutsideAreaCount);
  const widen = !result.includesNearby && outside > 0 ? (
    <ButtonLink href={self({ [discoveryParam.nearby]: "1" })} variant="secondary">
      Show {offerCountLabel(outside)} just outside their usual area
    </ButtonLink>
  ) : null;
  const nothing = result.priced.length === 0 && result.quoteRequired.length === 0;
  // A category priced only by quote (movers, caterers) has no price order to talk about.
  const quoteOnly = result.priced.length === 0 && result.quoteRequired.length > 0 && toInt(result.totalPriced) === 0;

  return (
    <>
      <div>
        <h2 id="results-heading" className="text-lg font-semibold">
          {quoteOnly ? `${offerCountLabel(result.quoteRequired.length)} near ${result.place.city}` : `${offerCountLabel(result.totalPriced)} with a price for your job`}
        </h2>
        {quoteOnly ? (
          <p className="mt-1 text-sm text-muted">These businesses look at each job and send you a price. Nothing is charged until you accept one.</p>
        ) : (
          <p className="mt-1 text-sm text-muted">
            {result.scope.answers.map((answer) => `${answer.label}: ${answer.displayValue}`).join(" · ")}. Totals are for exactly these answers;
            tax, if any, is added at checkout.
          </p>
        )}
      </div>

      {nothing ? (
        <EmptyState
          title={`No providers come to ${result.place.city} for this yet`}
          description={
            widen
              ? "Some providers work nearby and may still take the job."
              : "Try a different location, or remove a filter. More providers are joining."
          }
          action={widen ?? <ButtonLink href={`/location?next=${encodeURIComponent(self())}`}>Change location</ButtonLink>}
        />
      ) : null}

      {result.priced.length > 0 ? (
        <CompareForm
          max={maxCompare}
          hidden={
            <>
              <input type="hidden" name="category" value={categorySlug} />
              <ScopeHiddenInputs values={values} />
            </>
          }
        >
          <ul className="grid gap-4">
            {result.priced.map((offer) => (
              <li key={offer.serviceId}>
                <OfferCard offer={offer} priceHref={priceHref(offer.serviceId)} selectable />
              </li>
            ))}
          </ul>
        </CompareForm>
      ) : null}

      {result.nextCursor || hasMore ? (
        <div className="flex flex-wrap gap-3">
          {hasMore ? (
            <ButtonLink href={self()} variant="secondary">
              Back to the first results
            </ButtonLink>
          ) : null}
          {result.nextCursor ? (
            <ButtonLink href={self({ [discoveryParam.cursor]: result.nextCursor })} variant="secondary">
              More results
            </ButtonLink>
          ) : null}
        </div>
      ) : null}

      {!nothing && widen ? <div>{widen}</div> : null}

      {result.quoteRequired.length > 0 ? (
        <section aria-labelledby="quote-required-heading" className="grid gap-4">
          <div>
            <h2 id="quote-required-heading" className="text-lg font-semibold">
              Quote required
            </h2>
            <p className="mt-1 text-sm text-muted">
              {quoteOnly ? "Describe your job once and they each answer with a price." : "These providers price this job individually, so they are not part of the price order above."}
            </p>
            {requestsEnabled() ? (
              <div className="mt-3">
                <ButtonLink href={`/requests/new?${new URLSearchParams({ category: categorySlug, location: result.place.postalCode })}`} variant="secondary">
                  Post a request to get their prices
                </ButtonLink>
              </div>
            ) : null}
          </div>
          <ul className="grid gap-4">
            {result.quoteRequired.map((offer) => (
              <li key={offer.serviceId}>
                <OfferCard offer={offer} priceHref="" selectable={false} />
              </li>
            ))}
          </ul>
        </section>
      ) : null}
    </>
  );
}
