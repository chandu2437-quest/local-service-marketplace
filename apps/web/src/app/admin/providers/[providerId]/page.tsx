import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { moderationIntents } from "@/business-objects/provider";
import { isPlatformStaff } from "@/business-objects/user";
import { ModerationForm } from "@/components/admin/moderation-form";
import { BackLink, noticeText } from "@/components/business/shared";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { getProviderForAdmin } from "@/managers/admin-manager";
import { requireUser } from "@/managers/auth-manager";

export const metadata: Metadata = { title: "Review provider" };

const notices = {
  approved: "Provider approved. Their storefront is now live.",
  rejected: "Provider rejected. They can see your reason, fix their details and submit again.",
  suspended: "Provider suspended. Their storefront is hidden from customers.",
  reinstated: "Provider reinstated. Their storefront is live again.",
};

export default function AdminProviderPage(props: PageProps<"/admin/providers/[providerId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the provider" />}>
      <AdminProvider {...props} />
    </Suspense>
  );
}

function NoAdminAccess() {
  return (
    <Page title="Review provider">
      <EmptyState
        title="You don't have access to the admin console"
        description="This area is for platform administrators and support staff."
        action={<ButtonLink href="/">Go to home</ButtonLink>}
      />
    </Page>
  );
}

const formatDate = (value: string | null) =>
  value ? new Intl.DateTimeFormat("en-US", { dateStyle: "medium", timeStyle: "short", timeZone: "America/Chicago" }).format(new Date(value)) : "Not yet";

async function AdminProvider({ params, searchParams }: PageProps<"/admin/providers/[providerId]">) {
  const { providerId } = await params;
  const here = `/admin/providers/${providerId}`;
  const user = await requireUser(here);
  // The API enforces this too; here it only decides what to show.
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const provider = await loadOrNoAccess(() => getProviderForAdmin(providerId, here));
  if (!provider) return <NoAdminAccess />;
  const notice = noticeText(notices, (await searchParams).notice);
  const verification = provider.verification;
  const intents = moderationIntents(provider.status);

  return (
    <Page title={provider.displayName}>
      <BackLink href="/admin">Admin console</BackLink>
      <div className="grid max-w-3xl gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <Card>
          <h2 className="text-base font-semibold">Listing</h2>
          <dl className="mt-3 grid gap-3 text-sm sm:grid-cols-2">
            <div>
              <dt className="font-medium">Listing status</dt>
              <dd className="mt-1"><StatusBadge status={provider.status} /></dd>
            </div>
            <div>
              <dt className="font-medium">Type</dt>
              <dd className="mt-1 capitalize">{provider.typeKey}</dd>
            </div>
            <div>
              <dt className="font-medium">Storefront address</dt>
              <dd className="mt-1 break-all">
                {provider.status === "Active" ? (
                  <Link href={`/provider/${provider.slug}`} className="font-medium text-primary underline">
                    /provider/{provider.slug}
                  </Link>
                ) : (
                  `/provider/${provider.slug}`
                )}
              </dd>
            </div>
            <div>
              <dt className="font-medium">Time zone</dt>
              <dd className="mt-1">{provider.timeZoneId}</dd>
            </div>
            <div className="sm:col-span-2">
              <dt className="font-medium">About</dt>
              <dd className="mt-1 whitespace-pre-line">{provider.about || "Not provided"}</dd>
            </div>
          </dl>
        </Card>

        <Card>
          <h2 className="text-base font-semibold">Verification details</h2>
          <p className="mt-1 text-sm text-muted">Private. Shown only to the review team.</p>
          <dl className="mt-3 grid gap-3 text-sm sm:grid-cols-2">
            <div>
              <dt className="font-medium">Verification status</dt>
              <dd className="mt-1"><StatusBadge status={verification?.status ?? "NotSubmitted"} /></dd>
            </div>
            <div>
              <dt className="font-medium">Legal name</dt>
              <dd className="mt-1">{verification?.legalName || "Not provided"}</dd>
            </div>
            <div>
              <dt className="font-medium">Licence number</dt>
              <dd className="mt-1">{verification?.licenseNumber || "Not provided"}</dd>
            </div>
            <div>
              <dt className="font-medium">Insurance reference</dt>
              <dd className="mt-1">{verification?.insuranceReference || "Not provided"}</dd>
            </div>
            <div>
              <dt className="font-medium">Submitted</dt>
              <dd className="mt-1">{formatDate(verification?.submittedAtUtc ?? null)}</dd>
            </div>
            <div>
              <dt className="font-medium">Last reviewed</dt>
              <dd className="mt-1">{formatDate(verification?.reviewedAtUtc ?? null)}</dd>
            </div>
            {verification?.reviewReason ? (
              <div className="sm:col-span-2">
                <dt className="font-medium">Reason given at last review</dt>
                <dd className="mt-1">{verification.reviewReason}</dd>
              </div>
            ) : null}
          </dl>
        </Card>

        <Card>
          <h2 className="text-base font-semibold">Actions</h2>
          {intents.length === 0 ? (
            <p className="mt-2 text-sm text-muted">
              Nothing to do yet. This provider has not submitted their business for review.
            </p>
          ) : (
            <div className="mt-3">
              <ModerationForm key={provider.status} providerId={providerId} intents={intents} />
            </div>
          )}
        </Card>
      </div>
    </Page>
  );
}
