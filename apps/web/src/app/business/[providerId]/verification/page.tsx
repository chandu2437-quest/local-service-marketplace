import type { Metadata } from "next";
import { Suspense } from "react";
import { VerificationForm } from "@/components/business/forms";
import { BackLink, NoBusinessAccess } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { getProviderOnboarding, getProviderWorkspace } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Verification details" };

const lockedExplanations: Record<string, string> = {
  PendingReview: "Your business is being reviewed, so these details can't be changed right now. You will be able to edit them if we ask for changes.",
  Active: "Your business has been approved, so these details are locked. Contact support if something needs to change.",
  Suspended: "Your business is suspended, so these details are locked. Contact support if something needs to change.",
};

export default function VerificationPage(props: PageProps<"/business/[providerId]/verification">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading verification details" />}>
      <Verification {...props} />
    </Suspense>
  );
}

async function Verification({ params }: PageProps<"/business/[providerId]/verification">) {
  const { providerId } = await params;
  const here = `/business/${providerId}/verification`;
  await requireUser(here);
  const workspace = await loadOrNoAccess(() => getProviderWorkspace(providerId, here));
  // Verification details are for the owner; other members get neither the checklist nor the details.
  const onboarding = workspace ? await getProviderOnboarding(providerId, here) : null;
  if (!workspace || !onboarding) return <NoBusinessAccess title="Verification details" />;
  const saved = workspace.verification;

  return (
    <Page title="Verification details" intro="We check these before your business goes live.">
      <BackLink href={`/business/${providerId}`}>{workspace.displayName}</BackLink>
      <p className="mb-6 max-w-xl rounded-lg border border-border bg-surface px-4 py-3 text-sm">
        These details are private. Only our review team sees them; they are never shown to customers.
      </p>
      {workspace.status === "Draft" ? (
        <>
          {onboarding.verificationStatus === "Rejected" && onboarding.reviewReason ? (
            <div className="mb-6 max-w-xl rounded-lg border border-critical/30 bg-critical-surface px-4 py-3 text-sm">
              <h2 className="font-semibold text-critical">Why your business was not approved</h2>
              <p className="mt-1">{onboarding.reviewReason}</p>
            </div>
          ) : null}
          <VerificationForm
            providerId={providerId}
            initial={{
              legalName: saved?.legalName ?? "",
              licenseNumber: saved?.licenseNumber ?? "",
              insuranceReference: saved?.insuranceReference ?? "",
            }}
          />
        </>
      ) : (
        <Card className="max-w-xl">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="text-base font-semibold">Saved details</h2>
            <StatusBadge status={onboarding.verificationStatus} />
          </div>
          <p className="mt-2 text-sm text-muted">{lockedExplanations[workspace.status]}</p>
          <dl className="mt-4 grid gap-3 text-sm">
            <div>
              <dt className="font-medium">Legal name</dt>
              <dd>{saved?.legalName || "Not provided"}</dd>
            </div>
            <div>
              <dt className="font-medium">Licence number</dt>
              <dd>{saved?.licenseNumber || "Not provided"}</dd>
            </div>
            <div>
              <dt className="font-medium">Insurance reference</dt>
              <dd>{saved?.insuranceReference || "Not provided"}</dd>
            </div>
          </dl>
        </Card>
      )}
    </Page>
  );
}
