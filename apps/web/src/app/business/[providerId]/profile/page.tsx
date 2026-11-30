import type { Metadata } from "next";
import { Suspense } from "react";
import { timeZoneOptions } from "@/business-objects/time-zones";
import { ProfileForm, SlugForm } from "@/components/business/forms";
import { BackLink, NoBusinessAccess, noticeText } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { getProviderWorkspace } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Business profile" };

const notices = { "address-saved": "Storefront address changed." };

export default function ProfilePage(props: PageProps<"/business/[providerId]/profile">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your profile" />}>
      <Profile {...props} />
    </Suspense>
  );
}

async function Profile({ params, searchParams }: PageProps<"/business/[providerId]/profile">) {
  const { providerId } = await params;
  const here = `/business/${providerId}/profile`;
  await requireUser(here);
  const workspace = await loadOrNoAccess(() => getProviderWorkspace(providerId, here));
  if (!workspace) return <NoBusinessAccess title="Business profile" />;
  const notice = noticeText(notices, (await searchParams).notice);

  return (
    <Page title="Business profile" intro="What customers see on your storefront.">
      <BackLink href={`/business/${providerId}`}>{workspace.displayName}</BackLink>
      <div className="grid max-w-xl gap-6">
        {notice ? <Notice>{notice}</Notice> : null}
        <Card>
          <h2 className="mb-3 text-base font-semibold">Profile</h2>
          {/* A new row version means saved data changed, so the form starts again from it. */}
          <ProfileForm
            key={workspace.rowVersion}
            providerId={providerId}
            rowVersion={workspace.rowVersion}
            initial={{ displayName: workspace.displayName, about: workspace.about ?? "", timeZoneId: workspace.timeZoneId }}
            timeZones={timeZoneOptions(workspace.timeZoneId)}
          />
        </Card>
        <Card>
          <h2 className="mb-3 text-base font-semibold">Storefront address</h2>
          <SlugForm key={workspace.slug} providerId={providerId} slug={workspace.slug} />
        </Card>
      </div>
    </Page>
  );
}
