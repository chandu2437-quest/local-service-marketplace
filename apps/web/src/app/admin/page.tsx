import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { isPlatformStaff } from "@/business-objects/user";
import { ButtonLink, buttonClass } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { adminListLimit, listProvidersForAdmin } from "@/managers/admin-manager";
import { requireUser } from "@/managers/auth-manager";

export const metadata: Metadata = { title: "Admin console" };

export default function AdminPage({ searchParams }: PageProps<"/admin">) {
  return (
    <Page icon="shield" tone="sky" title="Admin console" intro="Providers on the platform and their verification status.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading providers">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Providers searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Providers({ searchParams }: Pick<PageProps<"/admin">, "searchParams">) {
  const user = await requireUser("/admin");
  const q = (await searchParams).q;
  const search = (Array.isArray(q) ? q[0] : q)?.trim().slice(0, 100) ?? "";
  // The API enforces this too; here it only decides what to show.
  if (!isPlatformStaff(user))
    return (
      <EmptyState
        title="You don't have access to the admin console"
        description="This area is for platform administrators and support staff."
        action={<ButtonLink href="/">Go to home</ButtonLink>}
      />
    );

  const [waiting, providers] = await Promise.all([
    listProvidersForAdmin("/admin", "PendingReview"),
    listProvidersForAdmin("/admin", undefined, search),
  ]);
  const providerLink = "inline-flex min-h-11 items-center font-medium text-primary underline";

  return (
    // A flex column, not a grid: a grid track would grow to the width of the scrolling table.
    <div className="flex flex-col gap-8">
      <section aria-labelledby="waiting-heading">
        <h2 id="waiting-heading" className="text-lg font-semibold">
          Waiting for review
        </h2>
        <div className="mt-3">
          {waiting.length === 0 ? (
            <EmptyState title="Nothing is waiting for review" description="New businesses appear here when their owners submit them." />
          ) : (
            <ul className="grid gap-2">
              {waiting.map((provider) => (
                <li key={provider.id} className="flex flex-wrap items-center justify-between gap-x-3 rounded-lg border border-border px-3 py-1">
                  <Link href={`/admin/providers/${provider.id}`} className={providerLink}>
                    {provider.displayName}
                  </Link>
                  <span className="text-sm capitalize text-muted">{provider.typeKey}</span>
                </li>
              ))}
            </ul>
          )}
        </div>
      </section>

      <section aria-labelledby="all-heading">
        <h2 id="all-heading" className="text-lg font-semibold">
          All providers
        </h2>
        <form action="/admin" method="get" role="search" className="mt-3 flex flex-wrap items-end gap-2">
          <div>
            <label htmlFor="provider-search" className="block text-sm font-medium">
              Find a provider
            </label>
            <input
              id="provider-search"
              name="q"
              type="search"
              defaultValue={search}
              maxLength={100}
              placeholder="Name or storefront address"
              className="mt-1 block min-h-11 w-72 max-w-full rounded-lg border border-border bg-background px-3 text-base"
            />
          </div>
          <button type="submit" className={buttonClass("secondary")}>
            Search
          </button>
          {search ? (
            <Link href="/admin" className={buttonClass("ghost")}>
              Clear
            </Link>
          ) : null}
        </form>
        <div className="mt-3">
          {providers.length >= adminListLimit ? (
            <p className="mb-3 text-sm text-muted">Showing the {adminListLimit} newest providers.</p>
          ) : null}
          {providers.length === 0 ? (
            <EmptyState title="No providers yet" />
          ) : (
            // Focusable so keyboard users can scroll the table sideways on small screens.
            <div role="region" aria-label="Providers table" tabIndex={0} className="overflow-x-auto rounded-xl border border-border">
              <table className="w-full min-w-[36rem] text-left text-sm">
                <caption className="sr-only">Providers and their verification status</caption>
                <thead className="bg-surface text-muted">
                  <tr>
                    <th scope="col" className="px-4 py-3 font-medium">Provider</th>
                    <th scope="col" className="px-4 py-3 font-medium">Type</th>
                    <th scope="col" className="px-4 py-3 font-medium">Listing</th>
                    <th scope="col" className="px-4 py-3 font-medium">Verification</th>
                  </tr>
                </thead>
                <tbody>
                  {providers.map((provider) => (
                    <tr key={provider.id} className="border-t border-border">
                      <th scope="row" className="px-4 py-1 font-medium">
                        <Link href={`/admin/providers/${provider.id}`} className={providerLink}>
                          {provider.displayName}
                        </Link>
                      </th>
                      <td className="px-4 py-3 capitalize">{provider.typeKey}</td>
                      <td className="px-4 py-3"><StatusBadge status={provider.status} /></td>
                      <td className="px-4 py-3"><StatusBadge status={provider.verificationStatus} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </section>
    </div>
  );
}
