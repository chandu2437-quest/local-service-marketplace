import type { Metadata } from "next";
import { Suspense } from "react";
import { defaultTimeZone, timeZoneOptions } from "@/business-objects/time-zones";
import { NewBusinessForm } from "@/components/business/forms";
import { BackLink } from "@/components/business/shared";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { ErrorState } from "@/components/ui/states";
import { requireUser } from "@/managers/auth-manager";
import { listProviderTypes } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Create a business" };

export default function NewBusinessPage() {
  return (
    <Page title="Create a business" intro="Start with the basics. You can add services, prices and your service area next.">
      <BackLink href="/business">Your businesses</BackLink>
      <Suspense
        fallback={
          <LoadingRegion label="Loading the form">
            <Skeleton className="h-80 max-w-xl" />
          </LoadingRegion>
        }
      >
        <NewBusiness />
      </Suspense>
    </Page>
  );
}

async function NewBusiness() {
  await requireUser("/business/new");
  const types = await listProviderTypes();
  if (types.length === 0)
    return <ErrorState title="New businesses can't be created right now" description="Please try again later." />;
  return (
    <NewBusinessForm
      types={types.map((type) => ({ value: type.key, label: type.name, description: type.description }))}
      timeZones={timeZoneOptions()}
      defaultTimeZone={defaultTimeZone}
    />
  );
}
