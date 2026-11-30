import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { ServiceEditor } from "@/components/business/service-editor";
import { BackLink, NoBusinessAccess } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { getCategoryDetails, listCategories, pricingModelRequiresQuote } from "@/managers/catalog-manager";
import { getProviderWorkspace } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Add a service" };

export default function NewServicePage(props: PageProps<"/business/[providerId]/services/new">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the service form" />}>
      <NewService {...props} />
    </Suspense>
  );
}

async function NewService({ params, searchParams }: PageProps<"/business/[providerId]/services/new">) {
  const { providerId } = await params;
  const { category: categoryParam } = await searchParams;
  const here = `/business/${providerId}/services/new`;
  await requireUser(here);
  if (!(await loadOrNoAccess(() => getProviderWorkspace(providerId, here)))) return <NoBusinessAccess title="Add a service" />;
  const servicesHref = `/business/${providerId}/services`;

  if (typeof categoryParam !== "string") {
    // Only categories that are open and have their questions defined can take services.
    const open = (await listCategories()).available.filter((category) => category.currentSchemaVersion !== null);
    return (
      <Page title="Add a service" intro="First, choose the kind of service.">
        <BackLink href={servicesHref}>Services</BackLink>
        {open.length === 0 ? (
          <EmptyState title="No categories are open yet" description="Categories are being added. Check back soon." />
        ) : (
          <ul className="grid gap-4 sm:grid-cols-2">
            {open.map((category) => (
              <li key={category.id}>
                <Card className="h-full">
                  <h2 className="text-base font-semibold">
                    <Link href={`${here}?category=${encodeURIComponent(category.slug)}`} className="inline-flex min-h-11 items-center text-primary underline">
                      {category.name}
                    </Link>
                  </h2>
                  <p className="text-sm text-muted">{category.description}</p>
                </Card>
              </li>
            ))}
          </ul>
        )}
      </Page>
    );
  }

  const details = await getCategoryDetails(categoryParam);
  if (!details || details.category.status !== "Active" || !details.currentSchema) notFound();
  const requiresQuote = await pricingModelRequiresQuote(details.currentSchema.pricingModelKey);

  return (
    <Page title="Add a service" intro={`Category: ${details.category.name}`}>
      <BackLink href={here}>Choose a different category</BackLink>
      <div className="max-w-3xl">
        <ServiceEditor
          providerId={providerId}
          categorySlug={details.category.slug}
          fields={details.currentSchema.inputSchema.fields ?? []}
          requiresQuote={requiresQuote}
          initialValues={{}}
          initialAddOnRows={[]}
        />
      </div>
    </Page>
  );
}
