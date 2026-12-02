import type { Metadata } from "next";
import { Suspense } from "react";
import { first, formatPlace } from "@/business-objects/discovery";
import { safeNextPath } from "@/business-objects/navigation";
import { LocationForm } from "@/components/discovery/location-form";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { getLocation } from "@/managers/discovery-manager";

export const metadata: Metadata = { title: "Your location" };

export default function LocationPage({ searchParams }: PageProps<"/location">) {
  return (
    <Page icon="home" tone="sky" title="Where do you need the service?" intro="We use this to show providers who come to you. A ZIP code or city is enough.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading your location">
            <Skeleton className="h-32 max-w-md" />
          </LoadingRegion>
        }
      >
        <Chooser searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Chooser({ searchParams }: Pick<PageProps<"/location">, "searchParams">) {
  const [query, location] = await Promise.all([searchParams, getLocation()]);
  return (
    <div className="grid gap-4">
      {location ? <p className="text-sm">Currently showing providers for {formatPlace(location)}.</p> : null}
      <LocationForm next={safeNextPath(first(query.next), "/")} current={location?.postalCode} />
    </div>
  );
}
