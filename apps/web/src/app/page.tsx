import { Suspense } from "react";
import type { Category } from "@/business-objects/catalog";
import { providerCountLabel } from "@/business-objects/provider";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { ErrorState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { listCategories } from "@/managers/catalog-manager";

export default function HomePage() {
  return (
    <>
      <section className="border-b border-border bg-surface">
        <div className="mx-auto w-full max-w-5xl px-4 py-10 md:py-16">
          <p className="text-sm font-medium text-primary">Serving Irving, Texas</p>
          <h1 className="mt-2 text-3xl font-semibold tracking-tight md:text-4xl">What do you need today?</h1>
          <p className="mt-3 max-w-2xl text-muted">
            Find local professionals, compare what is included and what it costs, and book without
            switching websites.
          </p>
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

      <section aria-labelledby="business-heading" className="mx-auto w-full max-w-5xl px-4 pb-12">
        <Card className="flex flex-col gap-4 bg-surface md:flex-row md:items-center md:justify-between md:p-6">
          <div>
            <h2 id="business-heading" className="text-lg font-semibold">
              Run a local business?
            </h2>
            <p className="mt-1 text-sm text-muted">A free storefront for individuals and companies. No fees for leads.</p>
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
      {all.map((category) => (
        <li key={category.id}>
          <CategoryCard category={category} />
        </li>
      ))}
    </ul>
  );
}

function CategoryCard({ category }: { category: Category }) {
  const comingSoon = category.status === "ComingSoon";
  return (
    <Card className={`flex h-full flex-col gap-2 ${comingSoon ? "bg-surface" : ""}`}>
      <div className="flex items-start justify-between gap-2">
        <h3 className="text-base font-semibold">{category.name}</h3>
        {comingSoon ? <StatusBadge status="ComingSoon" /> : null}
      </div>
      <p className="text-sm text-muted">{category.description}</p>
      {comingSoon ? null : <p className="mt-auto pt-1 text-sm font-medium">{providerCountLabel(category.activeProviderCount)}</p>}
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
