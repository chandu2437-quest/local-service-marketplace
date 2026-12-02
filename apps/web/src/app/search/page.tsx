import type { Metadata } from "next";
import Form from "next/form";
import Link from "next/link";
import { Suspense } from "react";
import { first } from "@/business-objects/discovery";
import { providerCountLabel } from "@/business-objects/provider";
import { Button, ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { TextField } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState, ErrorState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { ApiError } from "@/external-services/marketplace-api";
import { searchText } from "@/managers/discovery-manager";

export const metadata: Metadata = { title: "Search" };

export default function SearchPage({ searchParams }: PageProps<"/search">) {
  return (
    <Page icon="search" tone="violet" title="Search" intro="Find a service or a local business by name.">
      <Suspense
        fallback={
          <LoadingRegion label="Searching">
            <Skeleton className="h-40" />
          </LoadingRegion>
        }
      >
        <SearchResults searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function SearchResults({ searchParams }: Pick<PageProps<"/search">, "searchParams">) {
  const text = first((await searchParams).q).trim().slice(0, 80);
  let results: Awaited<ReturnType<typeof searchText>> | null = null;
  let problem: string | null = null;
  let failed = false;
  if (text !== "") {
    try {
      results = await searchText(text);
    } catch (error) {
      if (error instanceof ApiError && error.fieldErrors?.q) problem = error.fieldErrors.q.join(" ");
      else failed = true;
    }
  }
  const link = "font-semibold underline decoration-border underline-offset-4 hover:decoration-primary";

  return (
    <div className="grid gap-8">
      <Form action="/search" key={text} className="flex max-w-xl flex-wrap items-end gap-3">
        <TextField
          label="Service or business"
          name="q"
          type="search"
          defaultValue={text}
          errors={problem ? [problem] : undefined}
          className="min-w-0 flex-1"
          required
        />
        <Button type="submit">Search</Button>
      </Form>

      {failed ? (
        <ErrorState title="We couldn't search right now" description="Check your connection and try again." />
      ) : results && results.categories.length === 0 && results.providers.length === 0 ? (
        <EmptyState
          title={`Nothing found for "${text}"`}
          description="Try another word, such as cleaning or car wash, or browse every service."
          action={<ButtonLink href="/">See all services</ButtonLink>}
        />
      ) : results ? (
        <>
          {results.categories.length > 0 ? (
            <section aria-labelledby="search-services-heading">
              <h2 id="search-services-heading" className="text-lg font-semibold">
                Services
              </h2>
              <ul className="mt-3 grid gap-3 sm:grid-cols-2">
                {results.categories.map((category) => (
                  <li key={category.slug}>
                    <Card className="flex h-full flex-col gap-1">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <h3 className="text-base">
                          {category.status === "Active" ? (
                            <Link href={`/services/${category.slug}`} className={link}>
                              {category.name}
                            </Link>
                          ) : (
                            <span className="font-semibold">{category.name}</span>
                          )}
                        </h3>
                        {category.status === "Active" ? null : <StatusBadge status="ComingSoon" />}
                      </div>
                      <p className="text-sm text-muted">{category.description}</p>
                      {category.status === "Active" ? (
                        <p className="text-sm font-medium text-accent-teal">{providerCountLabel(category.activeProviderCount)}</p>
                      ) : null}
                    </Card>
                  </li>
                ))}
              </ul>
            </section>
          ) : null}
          {results.providers.length > 0 ? (
            <section aria-labelledby="search-providers-heading">
              <h2 id="search-providers-heading" className="text-lg font-semibold">
                Businesses
              </h2>
              <ul className="mt-3 grid gap-3 sm:grid-cols-2">
                {results.providers.map((provider) => (
                  <li key={provider.slug}>
                    <Card className="flex h-full flex-col gap-1">
                      <h3 className="text-base">
                        <Link href={`/provider/${provider.slug}`} className={link}>
                          {provider.displayName}
                        </Link>
                      </h3>
                      <p className="text-sm text-muted">
                        {provider.typeName}
                        {provider.city ? ` · ${provider.city}, ${provider.region}` : ""}
                      </p>
                    </Card>
                  </li>
                ))}
              </ul>
            </section>
          ) : null}
        </>
      ) : null}
    </div>
  );
}
