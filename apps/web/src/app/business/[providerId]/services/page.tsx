import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { formatDuration } from "@/business-objects/provider";
import { BackLink, NoBusinessAccess } from "@/components/business/shared";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StartingPrice } from "@/components/ui/price";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { listProviderServices } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Services" };

export default function ServicesPage(props: PageProps<"/business/[providerId]/services">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your services" />}>
      <Services {...props} />
    </Suspense>
  );
}

async function Services({ params }: PageProps<"/business/[providerId]/services">) {
  const { providerId } = await params;
  const here = `/business/${providerId}/services`;
  await requireUser(here);
  const services = await loadOrNoAccess(() => listProviderServices(providerId, here));
  if (!services) return <NoBusinessAccess title="Services" />;
  const addHref = `${here}/new`;

  return (
    <Page title="Services" intro="What you offer. Only published services are shown to customers.">
      <BackLink href={`/business/${providerId}`}>Back to your business</BackLink>
      {services.length === 0 ? (
        <EmptyState
          title="No services yet"
          description="Add your first service with its price. Publish it when you are happy with it."
          action={<ButtonLink href={addHref}>Add a service</ButtonLink>}
        />
      ) : (
        <>
          <ul className="grid gap-4 md:grid-cols-2">
            {services.map((service) => (
              <li key={service.id}>
                <Card className="flex h-full flex-col gap-1">
                  <div className="flex items-start justify-between gap-2">
                    <h2 className="text-base font-semibold">{service.name}</h2>
                    <StatusBadge status={service.status} />
                  </div>
                  <p className="text-sm text-muted">
                    {service.categoryName} · {formatDuration(service.durationMinutes)}
                  </p>
                  <p className="text-sm font-medium">
                    <StartingPrice amount={service.startingAmount} currency={service.currency} requiresQuote={service.requiresQuote} />
                  </p>
                  <Link href={`${here}/${service.id}`} className="mt-1 inline-flex min-h-11 items-center self-start font-medium text-primary underline">
                    Edit<span className="sr-only"> {service.name}</span>
                  </Link>
                </Card>
              </li>
            ))}
          </ul>
          <div className="mt-6">
            <ButtonLink href={addHref}>Add a service</ButtonLink>
          </div>
        </>
      )}
    </Page>
  );
}
