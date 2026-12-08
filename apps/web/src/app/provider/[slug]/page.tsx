import type { Metadata } from "next";
import { notFound, redirect } from "next/navigation";
import { Suspense } from "react";
import { brandName } from "@/business-objects/brand";
import { formatDuration, formatServiceArea } from "@/business-objects/provider";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { Price, StartingPrice } from "@/components/ui/price";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { formatDayIn } from "@/business-objects/growth";
import { staffTimeZone } from "@/business-objects/operations";
import { ReviewList } from "@/components/growth/reviews";
import { getProviderReviews, listStorefrontDeals } from "@/managers/growth-manager";
import { getPublicProvider, listPublicServices } from "@/managers/provider-manager";

export async function generateMetadata({ params }: PageProps<"/provider/[slug]">): Promise<Metadata> {
  const { slug } = await params;
  // A failure here must not hide the page's own error handling.
  const provider = await getPublicProvider(slug).catch(() => null);
  if (!provider) return { title: "Provider not found" };
  return { title: provider.displayName, description: provider.about ?? `${provider.displayName} on ${brandName}.` };
}

export default function StorefrontPage(props: PageProps<"/provider/[slug]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the storefront" />}>
      <Storefront {...props} />
    </Suspense>
  );
}

async function Storefront({ params }: PageProps<"/provider/[slug]">) {
  const { slug } = await params;
  const provider = await getPublicProvider(slug);
  if (!provider) notFound();
  // An old address still finds the provider; send visitors to the current one.
  if (provider.slug !== slug) redirect(`/provider/${provider.slug}`);
  const [services, deals, reviews] = await Promise.all([
    listPublicServices(provider.slug),
    listStorefrontDeals(provider.slug),
    getProviderReviews(provider.slug),
  ]);

  return (
    <Page title={provider.displayName}>
      <div className="grid gap-8">
        <section aria-label="About this provider" className="grid gap-3">
          <div className="flex flex-wrap items-center gap-2">
            {provider.isVerified ? <StatusBadge status="Verified" tone="positive" /> : null}
            <StatusBadge status={provider.typeName} tone="neutral" />
          </div>
          {provider.serviceAreas.length > 0 ? (
            <p className="text-sm">
              <span className="font-medium">Serves:</span> {provider.serviceAreas.map(formatServiceArea).join("; ")}
            </p>
          ) : null}
          {provider.about ? <p className="max-w-2xl whitespace-pre-line">{provider.about}</p> : null}
        </section>

        {deals.length > 0 ? (
          <section aria-labelledby="deals-heading">
            <h2 id="deals-heading" className="text-xl font-semibold">
              Deals
            </h2>
            <ul className="mt-4 grid gap-3 md:grid-cols-2">
              {deals.map((deal) => (
                <li key={deal.id} className="rounded-xl border border-attention/30 bg-attention-surface p-4">
                  <h3 className="text-base font-semibold">
                    {deal.title}: {deal.percentOff}% off {deal.serviceName}
                  </h3>
                  <p className="mt-1 text-sm">
                    {deal.fromAmount !== null ? (
                      <>
                        From <Price amount={deal.fromAmount} currency={deal.currency} /> with the deal.{" "}
                      </>
                    ) : null}
                    Ends {formatDayIn(deal.endsAtUtc, staffTimeZone)}.
                  </p>
                  <div className="mt-3">
                    <ButtonLink href={`/quote?service=${deal.serviceId}`} variant="secondary" aria-label={`Get a price for ${deal.serviceName} with the deal`}>
                      Get a price
                    </ButtonLink>
                  </div>
                </li>
              ))}
            </ul>
          </section>
        ) : null}

        <section aria-labelledby="menu-heading">
          <h2 id="menu-heading" className="text-xl font-semibold">
            Services
          </h2>
          <div className="mt-4">
            {services.length === 0 ? (
              <EmptyState title="No services listed yet" description="This provider has not published any services. Check back soon." />
            ) : (
              <ul className="grid gap-4 md:grid-cols-2">
                {services.map((service) => (
                  <li key={service.id}>
                    <Card className="flex h-full flex-col gap-2">
                      <div className="flex flex-wrap items-start justify-between gap-x-3 gap-y-1">
                        <h3 className="text-base font-semibold">{service.name}</h3>
                        <p className="text-base font-semibold">
                          <StartingPrice amount={service.startingAmount} currency={service.currency} requiresQuote={service.requiresQuote} />
                        </p>
                      </div>
                      <p className="text-sm text-muted">
                        {service.categoryName} · About {formatDuration(service.durationMinutes)}
                      </p>
                      {service.description ? <p className="whitespace-pre-line text-sm">{service.description}</p> : null}
                      {service.addOns.length > 0 ? (
                        <div className="mt-1 text-sm">
                          <h4 className="font-medium">Add-ons</h4>
                          <ul className="mt-1 grid gap-1">
                            {service.addOns.map((addOn) => (
                              <li key={addOn.key} className="flex justify-between gap-3">
                                <span>{addOn.label}</span>
                                <span>
                                  + <Price amount={addOn.amount} currency={service.currency} />
                                </span>
                              </li>
                            ))}
                          </ul>
                        </div>
                      ) : null}
                      {service.requiresQuote ? null : (
                        <div className="mt-auto pt-2">
                          <ButtonLink href={`/quote?service=${service.id}`} variant="secondary" aria-label={`Get a price for ${service.name}`}>
                            Get a price
                          </ButtonLink>
                        </div>
                      )}
                    </Card>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </section>

        <section aria-labelledby="reviews-heading">
          <h2 id="reviews-heading" className="text-xl font-semibold">
            Reviews
          </h2>
          <div className="mt-4">
            <ReviewList reviews={reviews} />
          </div>
        </section>
      </div>
    </Page>
  );
}
