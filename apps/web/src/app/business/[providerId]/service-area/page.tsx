import type { Metadata } from "next";
import { Suspense } from "react";
import { formatServiceArea, radiusKm } from "@/business-objects/provider";
import { ServiceAreaForm } from "@/components/business/forms";
import { BackLink, NoBusinessAccess } from "@/components/business/shared";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { getProviderOnboarding } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Service area" };

export default function ServiceAreaPage(props: PageProps<"/business/[providerId]/service-area">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your service area" />}>
      <ServiceArea {...props} />
    </Suspense>
  );
}

async function ServiceArea({ params }: PageProps<"/business/[providerId]/service-area">) {
  const { providerId } = await params;
  const here = `/business/${providerId}/service-area`;
  await requireUser(here);
  const onboarding = await loadOrNoAccess(() => getProviderOnboarding(providerId, here));
  if (!onboarding) return <NoBusinessAccess title="Service area" />;
  const area = onboarding.serviceArea;

  return (
    <Page title="Service area" intro="Where you take jobs. Customers outside this area will not be offered your services.">
      <BackLink href={`/business/${providerId}`}>Back to your business</BackLink>
      {area ? <p className="mb-4 text-sm">Currently: {formatServiceArea(area)}.</p> : null}
      <ServiceAreaForm
        providerId={providerId}
        initial={{ postalCode: area?.postalCode ?? "", serviceRadiusKm: area ? String(radiusKm(area)) : "" }}
      />
    </Page>
  );
}
