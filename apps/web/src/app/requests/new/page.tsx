import type { Metadata } from "next";
import { Suspense } from "react";
import { first } from "@/business-objects/discovery";
import { RequestForm } from "@/components/request/forms";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { requireUser } from "@/managers/auth-manager";
import { listCategories } from "@/managers/catalog-manager";
import { requireRequestsEnabled } from "@/managers/request-manager";

export const metadata: Metadata = { title: "Post a request" };

export default function NewRequestPage(props: PageProps<"/requests/new">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the request form" />}>
      <NewRequest {...props} />
    </Suspense>
  );
}

async function NewRequest({ searchParams }: PageProps<"/requests/new">) {
  await requireRequestsEnabled();
  const query = await searchParams;
  await requireUser("/requests/new");
  const { available } = await listCategories();

  return (
    <Page
      icon="search"
      tone="teal"
      title="Post a request"
      intro="Tell nearby providers what you need. A few of them are invited to send you a price, and you choose the offer you like. Posting is free."
    >
      {available.length === 0 ? (
        <EmptyState title="No services are open for requests yet" description="Check back soon." />
      ) : (
        <div className="grid gap-6 md:grid-cols-[2fr_1fr]">
          <Card>
            <RequestForm
              categories={available.map((category) => ({ value: category.id, label: category.name }))}
              defaultCategoryId={available.find((category) => category.slug === first(query.category))?.id}
              defaultLocation={first(query.location)}
              today={new Date().toISOString().slice(0, 10)}
            />
          </Card>
          <Card className="self-start">
            <h2 className="text-base font-semibold">What providers see</h2>
            <ul className="mt-3 grid list-disc gap-2 pl-5 text-sm text-muted">
              <li>What you need and your description.</li>
              <li>Your ZIP code area, preferred day and budget.</li>
              <li>Not your name, email, phone number or address.</li>
            </ul>
            <p className="mt-3 text-sm text-muted">The provider you book gets your address only once your booking is paid.</p>
          </Card>
        </div>
      )}
    </Page>
  );
}
