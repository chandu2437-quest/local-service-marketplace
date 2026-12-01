import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { roleLabel } from "@/business-objects/user";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { requireUser } from "@/managers/auth-manager";
import { listMyProviders } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Your businesses" };

export default function BusinessPage() {
  return (
    <Page icon="store" tone="amber" title="Your businesses" intro="Businesses you own or work for.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading your businesses">
            <div className="grid gap-4 md:grid-cols-2">
              <Skeleton className="h-28" />
              <Skeleton className="h-28" />
            </div>
          </LoadingRegion>
        }
      >
        <Businesses />
      </Suspense>
    </Page>
  );
}

async function Businesses() {
  await requireUser("/business");
  const providers = await listMyProviders("/business");

  if (providers.length === 0)
    return (
      <EmptyState
        title="You don't have a business here yet"
        description="Create a free storefront, add your services and prices, and send it for review. It is free for individuals and companies."
        action={<ButtonLink href="/business/new">Create a business</ButtonLink>}
      />
    );

  return (
    <>
      <ul className="grid gap-4 md:grid-cols-2">
        {providers.map((provider) => (
          <li key={provider.id}>
            <Card className="flex h-full flex-col gap-2">
              <div className="flex items-start justify-between gap-2">
                <h2 className="text-base font-semibold">
                  <Link href={`/business/${provider.id}`} className="inline-flex min-h-11 items-center text-primary underline">
                    {provider.displayName}
                  </Link>
                </h2>
                <StatusBadge status={provider.status} />
              </div>
              <p className="text-sm text-muted">{provider.myRole ? `Your role: ${roleLabel(provider.myRole)}` : null}</p>
              <p className="break-all text-sm text-muted">Storefront address: /provider/{provider.slug}</p>
            </Card>
          </li>
        ))}
      </ul>
      <div className="mt-6">
        <ButtonLink href="/business/new" variant="secondary">
          Create a business
        </ButtonLink>
      </div>
    </>
  );
}
