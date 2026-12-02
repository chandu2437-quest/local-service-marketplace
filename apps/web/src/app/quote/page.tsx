import type { Metadata } from "next";
import Form from "next/form";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { addOnsFromParams, first, formatDistance, formatPlace, scopeQuery, scopeValuesFromParams } from "@/business-objects/discovery";
import { formatMoney } from "@/business-objects/money";
import { formatDuration } from "@/business-objects/provider";
import { buildScopeInputs, mapPreviewErrors, previewInput } from "@/business-objects/scope-inputs";
import type { components } from "@/data-objects/api";
import { LocationForm } from "@/components/discovery/location-form";
import { SaveQuoteForm } from "@/components/discovery/save-quote-form";
import { ScopeFields, ScopeHiddenInputs } from "@/components/discovery/scope-fields";
import { Button, ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { CheckboxField, ErrorSummary } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { PriceBreakdownTable } from "@/components/ui/price-breakdown";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState, ErrorState } from "@/components/ui/states";
import { ApiError } from "@/external-services/marketplace-api";
import { getLocation, getPublicService, priceService } from "@/managers/discovery-manager";

export const metadata: Metadata = { title: "Price details" };

export default function QuoteBuilderPage(props: PageProps<"/quote">) {
  return (
    <Suspense fallback={<PageSkeleton label="Working out the price" />}>
      <QuoteBuilder {...props} />
    </Suspense>
  );
}

async function QuoteBuilder({ searchParams }: PageProps<"/quote">) {
  const query = await searchParams;
  const serviceId = first(query.service);
  const [details, location] = await Promise.all([serviceId ? getPublicService(serviceId) : null, getLocation()]);
  if (!details) notFound();
  const { service, providerSlug, providerName } = details;
  const fields = service.inputSchema.fields ?? [];
  const values = scopeValuesFromParams(fields, query);
  const addOns = addOnsFromParams(query, service.addOns.map((addOn) => addOn.key));
  const self = `/quote?${scopeQuery(values, { service: service.id, [previewInput.addOn]: addOns })}`;
  const title = `${service.name} by ${providerName}`;
  const storefront = `/provider/${providerSlug}`;

  if (service.requiresQuote)
    return (
      <Page title={title}>
        <EmptyState
          title="This provider prices each job individually"
          description="There is no instant price for this service. Requests for a quote from providers are coming soon."
          action={<ButtonLink href={storefront}>View storefront</ButtonLink>}
        />
      </Page>
    );
  if (!location)
    return (
      <Page title={title} intro="Tell us where the job is, so we can check this provider comes to you.">
        <LocationForm next={self} submitLabel="Show the price" />
      </Page>
    );

  const { inputs, errors } = buildScopeInputs(fields, values);
  let fieldErrors: Record<string, string[]> = { ...errors };
  let summary: string[] = [];
  let priced: components["schemas"]["ServicePriceResponse"] | null = null;
  let failed = false;
  if (Object.keys(errors).length === 0) {
    try {
      priced = await priceService(service.id, location.postalCode, inputs, addOns);
    } catch (error) {
      if (error instanceof ApiError && error.fieldErrors) {
        const mapped = mapPreviewErrors(error.fieldErrors);
        fieldErrors = mapped.fieldErrors;
        summary = mapped.summary;
      } else failed = true;
    }
  }
  const offer = priced?.offer;

  return (
    <Page
      title={title}
      intro={
        <>
          {service.categoryName} · About {formatDuration(service.durationMinutes)} ·{" "}
          <Link href={storefront} className="font-medium text-primary underline">
            View storefront
          </Link>
        </>
      }
    >
      <div className="grid gap-8 lg:grid-cols-2 lg:items-start">
        <Card>
          <h2 className="text-lg font-semibold">Your job</h2>
          <p className="mt-1 text-sm text-muted">
            In {formatPlace(location)}.{" "}
            <Link href={`/location?next=${encodeURIComponent(self)}`} className="font-medium text-primary underline">
              Change location
            </Link>
          </p>
          {service.description ? <p className="mt-3 whitespace-pre-line text-sm">{service.description}</p> : null}
          <Form action="/quote" key={self} className="mt-4 grid gap-4">
            <input type="hidden" name="service" value={service.id} />
            <ErrorSummary messages={summary} />
            <ScopeFields fields={fields} values={values} errors={fieldErrors} />
            {service.addOns.length > 0 ? (
              <fieldset>
                <legend className="text-sm font-semibold">Optional extras</legend>
                {service.addOns.map((addOn) => (
                  <CheckboxField
                    key={addOn.key}
                    name={previewInput.addOn}
                    value={addOn.key}
                    label={`${addOn.label} (+ ${formatMoney(addOn.amount, service.currency)})`}
                    defaultChecked={addOns.includes(addOn.key)}
                  />
                ))}
              </fieldset>
            ) : null}
            <Button type="submit" variant="secondary" className="justify-self-start">
              Update price
            </Button>
          </Form>
        </Card>

        <section aria-labelledby="price-heading" className="grid gap-4">
          <h2 id="price-heading" className="sr-only">
            Price
          </h2>
          {failed ? (
            <ErrorState
              title="We couldn't work out the price"
              description="Check your connection and try again."
              action={
                <ButtonLink href={self} variant="secondary">
                  Try again
                </ButtonLink>
              }
            />
          ) : offer?.price ? (
            <>
              <PriceBreakdownTable caption="Price for your job" lines={offer.price.lines} total={offer.price.total} currency={offer.price.currency}>
                {offer.price.minimumApplied ? (
                  <p className="border-t border-border px-4 py-3 text-sm text-muted">
                    These answers add up to <Price amount={offer.price.subtotal} currency={offer.price.currency} />, which is below this
                    provider&apos;s minimum charge, so the minimum applies.
                  </p>
                ) : null}
                <p className="border-t border-border px-4 py-3 text-sm text-muted">
                  {offer.provider.displayName} is {formatDistance(offer.provider.distanceMeters).replace(" away", "")} from{" "}
                  {priced!.place.city}. Tax, if any, is added at checkout.
                </p>
              </PriceBreakdownTable>
              {offer.provider.insideServiceArea ? (
                <Card className="grid gap-3">
                  <p className="text-sm">
                    Save this price to hold it while you decide. A saved price cannot change, even if the provider updates their prices.
                  </p>
                  <SaveQuoteForm>
                    <input type="hidden" name="serviceId" value={service.id} />
                    <ScopeHiddenInputs values={values} />
                    {addOns.map((key) => (
                      <input key={key} type="hidden" name={previewInput.addOn} value={key} />
                    ))}
                  </SaveQuoteForm>
                </Card>
              ) : (
                <p role="status" className="rounded-lg border border-attention/30 bg-attention-surface px-4 py-3 text-sm text-attention">
                  {priced!.place.city} is just outside this provider&apos;s usual area, so this price is an estimate and cannot be saved.
                </p>
              )}
            </>
          ) : (
            <p className="text-muted">Fix the highlighted answers, then choose Update price.</p>
          )}
        </section>
      </div>
    </Page>
  );
}
