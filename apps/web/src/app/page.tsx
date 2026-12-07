import Form from "next/form";
import Link from "next/link";
import { Suspense } from "react";
import type { Category } from "@/business-objects/catalog";
import { providerCountLabel } from "@/business-objects/provider";
import { Button, ButtonLink } from "@/components/ui/button";
import { categoryIcon, categoryTone } from "@/business-objects/category-visuals";
import { Card } from "@/components/ui/card";
import { IconTile, type IconName, type Tone } from "@/components/ui/icons";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { ErrorState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { listCategories } from "@/managers/catalog-manager";
import { dealsEnabled } from "@/managers/growth-manager";
import { requestsEnabled } from "@/managers/request-manager";

const heroIcons: { name: IconName; tone: Tone }[] = [
  { name: "sparkles", tone: "teal" },
  { name: "car", tone: "sky" },
  { name: "wrench", tone: "amber" },
  { name: "home", tone: "violet" },
  { name: "bolt", tone: "rose" },
  { name: "calendar", tone: "teal" },
];

export default function HomePage() {
  return (
    <>
      <section className="relative overflow-hidden border-b border-border bg-linear-to-br from-accent-teal-surface via-background to-accent-sky-surface">
        <div className="mx-auto grid w-full max-w-5xl items-center gap-8 px-4 py-10 md:grid-cols-[1fr_auto] md:py-16">
          <div>
            <p className="inline-flex items-center gap-2 rounded-full bg-background/80 px-3 py-1 text-sm font-medium text-accent-teal shadow-sm">
              <span aria-hidden="true" className="size-2 animate-glow rounded-full bg-primary" />
              Serving Irving, Texas
            </p>
            <h1 className="mt-3 text-3xl font-semibold tracking-tight md:text-5xl">
              What do you need{" "}
              <span className="bg-linear-to-r from-primary via-accent-sky to-accent-violet bg-clip-text text-transparent">today?</span>
            </h1>
            <p className="mt-3 max-w-2xl text-muted">
              Find local professionals, compare what is included and what it costs, and book without
              switching websites.
            </p>
            <Form action="/search" className="mt-5 flex max-w-xl flex-wrap items-end gap-3">
              <div className="min-w-0 flex-1">
                <label htmlFor="home-search" className="block text-sm font-medium">
                  Search for a service or business
                </label>
                <input
                  id="home-search"
                  name="q"
                  type="search"
                  required
                  placeholder="Cleaning, car wash, a business name"
                  className="mt-1 block min-h-11 w-full rounded-lg border border-border bg-background px-3 text-base"
                />
              </div>
              <Button type="submit">Find services</Button>
            </Form>
          </div>
          {/* Decorative: a small cluster of service icons, each drifting at its own pace. */}
          <div aria-hidden="true" className="grid grid-cols-3 gap-3 justify-self-start md:justify-self-end">
            {heroIcons.map((item, index) => (
              <IconTile
                key={item.name}
                name={item.name}
                tone={item.tone}
                size="lg"
                motion="float"
                className={`shadow-sm ${index % 2 === 1 ? "mt-3" : ""}`}
                delayMs={index * 450}
              />
            ))}
          </div>
        </div>
      </section>

      <section aria-labelledby="services-heading" className="mx-auto w-full max-w-5xl px-4 py-8 md:py-12">
        <h2 id="services-heading" className="text-xl font-semibold">
          Services
        </h2>
        <div className="mt-4">
          <Suspense fallback={<CategoriesLoading />}>
            <Categories />
          </Suspense>
        </div>
      </section>

      {dealsEnabled() ? (
        <section aria-labelledby="deals-heading" className="mx-auto w-full max-w-5xl px-4 pb-6">
          <Card className="flex flex-col gap-4 bg-linear-to-r from-accent-amber-surface/60 via-background to-accent-rose-surface/60 md:flex-row md:items-center md:justify-between md:p-6">
            <div className="flex items-center gap-4">
              <IconTile name="sparkles" tone="amber" size="lg" motion="hover" />
              <div>
                <h2 id="deals-heading" className="text-lg font-semibold">
                  Deals near you
                </h2>
                <p className="mt-1 text-sm text-muted">Limited-time prices from local providers. The discount shows as a line in the price.</p>
              </div>
            </div>
            <ButtonLink href="/deals" variant="secondary" className="self-start md:self-auto">
              See deals
            </ButtonLink>
          </Card>
        </section>
      ) : null}

      {requestsEnabled() ? (
        <section aria-labelledby="request-heading" className="mx-auto w-full max-w-5xl px-4 pb-6">
          <Card className="flex flex-col gap-4 bg-linear-to-r from-accent-teal-surface/60 via-background to-accent-sky-surface/60 md:flex-row md:items-center md:justify-between md:p-6">
            <div className="flex items-center gap-4">
              <IconTile name="search" tone="teal" size="lg" motion="hover" />
              <div>
                <h2 id="request-heading" className="text-lg font-semibold">
                  Need something custom?
                </h2>
                <p className="mt-1 text-sm text-muted">Describe the job and a few nearby providers send you a price. You pick the offer you like.</p>
              </div>
            </div>
            <ButtonLink href="/requests/new" variant="secondary" className="self-start md:self-auto">
              Post a request
            </ButtonLink>
          </Card>
        </section>
      ) : null}

      <section aria-labelledby="business-heading" className="mx-auto w-full max-w-5xl px-4 pb-12">
        <Card className="group flex flex-col gap-4 bg-linear-to-r from-accent-amber-surface/60 via-background to-accent-rose-surface/60 md:flex-row md:items-center md:justify-between md:p-6">
          <div className="flex items-center gap-4">
            <IconTile name="store" tone="amber" size="lg" motion="hover" />
            <div>
              <h2 id="business-heading" className="text-lg font-semibold">
                Run a local business?
              </h2>
              <p className="mt-1 text-sm text-muted">A free storefront for individuals and companies. No fees for leads.</p>
            </div>
          </div>
          <ButtonLink href="/business" className="self-start md:self-auto">
            List your business
          </ButtonLink>
        </Card>
      </section>
    </>
  );
}

async function Categories() {
  let categories: Awaited<ReturnType<typeof listCategories>>;
  try {
    categories = await listCategories();
  } catch {
    return (
      <ErrorState
        title="We couldn't load services"
        description="Check your connection and try again."
        action={
          <ButtonLink href="/" variant="secondary">
            Try again
          </ButtonLink>
        }
      />
    );
  }

  const all = [...categories.available, ...categories.comingSoon];
  if (all.length === 0) return <p className="text-muted">Services are being added. Check back soon.</p>;

  return (
    <ul className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
      {all.map((category, index) => (
        <li key={category.id} className="animate-pop-in" style={{ animationDelay: `${index * 70}ms` }}>
          <CategoryCard category={category} index={index} />
        </li>
      ))}
    </ul>
  );
}

function CategoryCard({ category, index }: { category: Category; index: number }) {
  const comingSoon = category.status === "ComingSoon";
  return (
    <Card className={`group relative flex h-full flex-col gap-3 transition-transform duration-200 hover:-translate-y-0.5 ${comingSoon ? "bg-background/70" : ""}`}>
      <div className="flex items-start justify-between gap-2">
        <div className="flex items-center gap-3">
          <IconTile name={categoryIcon(category.slug, category.name)} tone={categoryTone(index)} motion="hover" />
          <h3 className="text-base font-semibold">
            {comingSoon ? (
              category.name
            ) : (
              // The whole card is the link's target.
              <Link href={`/services/${category.slug}`} className="after:absolute after:inset-0 after:rounded-xl focus-visible:outline-none focus-visible:after:outline-2 focus-visible:after:outline-primary">
                {category.name}
              </Link>
            )}
          </h3>
        </div>
        {comingSoon ? <StatusBadge status="ComingSoon" /> : null}
      </div>
      <p className="text-sm text-muted">{category.description}</p>
      {comingSoon ? null : <p className="mt-auto pt-1 text-sm font-medium text-accent-teal">{providerCountLabel(category.activeProviderCount)}</p>}
    </Card>
  );
}

function CategoriesLoading() {
  return (
    <LoadingRegion label="Loading services">
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {Array.from({ length: 6 }, (_, index) => (
          <Skeleton key={index} className="h-24" />
        ))}
      </div>
    </LoadingRegion>
  );
}
