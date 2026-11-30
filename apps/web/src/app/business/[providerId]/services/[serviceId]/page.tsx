import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { rulesToFormValues } from "@/business-objects/price-rules";
import { PricePreview } from "@/components/business/price-preview";
import { ServiceEditor, ServiceStatusActions } from "@/components/business/service-editor";
import { BackLink, NoBusinessAccess, noticeText } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StartingPrice } from "@/components/ui/price";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { getProviderService } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Edit service" };

const notices = {
  created: "Service saved as a draft. Publish it when you are ready for customers to see it.",
  saved: "Changes saved.",
  published: "Service published. Customers can see it once your business is live.",
  archived: "Service archived. Customers no longer see it.",
};

const statusExplanations: Record<string, string> = {
  Draft: "Only you can see this service. Publish it to show it to customers.",
  Published: "Customers can see this service on your storefront once your business is live.",
  Archived: "This service is hidden from customers. Publish it to bring it back.",
};

export default function EditServicePage(props: PageProps<"/business/[providerId]/services/[serviceId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the service" />}>
      <EditService {...props} />
    </Suspense>
  );
}

async function EditService({ params, searchParams }: PageProps<"/business/[providerId]/services/[serviceId]">) {
  const { providerId, serviceId } = await params;
  const here = `/business/${providerId}/services/${serviceId}`;
  await requireUser(here);
  const service = await loadOrNoAccess(() => getProviderService(serviceId, here));
  if (!service) return <NoBusinessAccess title="Edit service" />;
  const { summary } = service;
  if (summary.providerId !== providerId) notFound();
  const notice = noticeText(notices, (await searchParams).notice);
  const fields = service.inputSchema.fields ?? [];
  const pricing = rulesToFormValues(service.priceRules, fields);
  const addOns = (service.priceRules?.addOns ?? []).flatMap((addOn) =>
    addOn.key ? [{ key: addOn.key, label: addOn.label ?? addOn.key, amount: addOn.amount, currency: summary.currency }] : [],
  );

  return (
    <Page title="Edit service" intro={`Category: ${summary.categoryName}`}>
      <BackLink href={`/business/${providerId}/services`}>Services</BackLink>
      <div className="grid max-w-3xl gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <Card>
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="text-base font-semibold">Status</h2>
            <StatusBadge status={summary.status} />
          </div>
          <p className="mt-2 text-sm">{statusExplanations[summary.status]}</p>
          <p className="mt-1 text-sm text-muted">
            Customers see: <StartingPrice amount={summary.startingAmount} currency={summary.currency} requiresQuote={summary.requiresQuote} />.
            Publishing uses the last saved version, so save your changes first.
          </p>
          <div className="mt-3">
            <ServiceStatusActions providerId={providerId} serviceId={serviceId} status={summary.status} />
          </div>
        </Card>

        {/* A new row version means saved data changed, so the editor starts again from it. */}
        <ServiceEditor
          key={service.rowVersion}
          providerId={providerId}
          service={{ id: serviceId, rowVersion: service.rowVersion }}
          fields={fields}
          requiresQuote={summary.requiresQuote}
          initialValues={{
            ...pricing.values,
            name: summary.name,
            description: service.description,
            durationMinutes: String(summary.durationMinutes),
          }}
          initialAddOnRows={pricing.addOnRows}
        />

        {!summary.requiresQuote && service.priceRules ? (
          <section aria-labelledby="preview-heading" className="border-t border-border pt-6">
            <h2 id="preview-heading" className="text-lg font-semibold">
              Try your prices
            </h2>
            <p className="mb-4 mt-1 text-sm text-muted">
              Answer as a customer would to see what they would pay, using the prices you last saved.
            </p>
            <PricePreview key={service.rowVersion} providerId={providerId} serviceId={serviceId} fields={fields} addOns={addOns} />
          </section>
        ) : null}
      </div>
    </Page>
  );
}
