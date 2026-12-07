import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { formatServiceArea, onboardingStepHref, providerStatusExplanation } from "@/business-objects/provider";
import { roleLabel } from "@/business-objects/user";
import { SubmitForReviewForm } from "@/components/business/forms";
import { BackLink, NoBusinessAccess, noticeText } from "@/components/business/shared";
import { ButtonLink } from "@/components/ui/button";
import { requestsEnabled } from "@/managers/request-manager";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { formatWhen } from "@/business-objects/booking";
import { share } from "@/business-objects/growth";
import { formatMoney } from "@/business-objects/money";
import { dealsEnabled, getProviderSummary } from "@/managers/growth-manager";
import { getProviderOnboarding, getProviderWorkspace } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Your business" };

const notices = {
  created: "Your business was created. Work through the steps below to get it ready for customers.",
  "profile-saved": "Profile saved.",
  "service-area-saved": "Service area saved.",
  "verification-saved": "Verification details saved.",
  submitted: "Thanks. Your business was sent for review.",
};

export default function BusinessDashboardPage(props: PageProps<"/business/[providerId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your business" />}>
      <Dashboard {...props} />
    </Suspense>
  );
}

async function Dashboard({ params, searchParams }: PageProps<"/business/[providerId]">) {
  const { providerId } = await params;
  const here = `/business/${providerId}`;
  await requireUser(here);
  const workspace = await loadOrNoAccess(() => getProviderWorkspace(providerId, here));
  if (!workspace) return <NoBusinessAccess />;
  const [onboarding, summary] = await Promise.all([getProviderOnboarding(providerId, here), getProviderSummary(providerId, here)]);
  const notice = noticeText(notices, (await searchParams).notice);
  const rejectionReason = onboarding?.verificationStatus === "Rejected" ? onboarding.reviewReason : null;

  return (
    <Page title={workspace.displayName}>
      <BackLink href="/business">Your businesses</BackLink>
      <div className="grid gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <Card>
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="text-base font-semibold">Status</h2>
            <StatusBadge status={workspace.status} />
          </div>
          <p className="mt-2 text-sm">{providerStatusExplanation(workspace.status, onboarding?.verificationStatus)}</p>
          {rejectionReason ? (
            <div className="mt-3 rounded-lg border border-critical/30 bg-critical-surface px-4 py-3 text-sm">
              <h3 className="font-semibold text-critical">Why it was not approved</h3>
              <p className="mt-1">{rejectionReason}</p>
            </div>
          ) : null}
          {workspace.myRole ? <p className="mt-2 text-sm text-muted">Your role: {roleLabel(workspace.myRole)}</p> : null}
        </Card>

        {workspace.status === "Active" ? (
          <Card>
            <h2 className="text-base font-semibold">How you are doing</h2>
            <dl className="mt-3 grid gap-3 text-sm sm:grid-cols-3">
              <div className="rounded-lg border border-border px-3 py-2">
                <dt className="text-muted">Jobs today</dt>
                <dd className="text-xl font-semibold">{summary.jobsToday}</dd>
                <dd className="text-muted">{summary.nextJobUtc ? `Next job: ${formatWhen(summary.nextJobUtc, summary.timeZoneId)}` : "No upcoming job"}</dd>
              </div>
              <div className="rounded-lg border border-border px-3 py-2">
                <dt className="text-muted">Earned this month</dt>
                <dd className="text-xl font-semibold">{formatMoney(summary.earnedThisMonth, summary.currency)}</dd>
                <dd className="text-muted">
                  From {summary.completedThisMonth} completed {Number(summary.completedThisMonth) === 1 ? "job" : "jobs"}, after refunds and{" "}
                  {formatMoney(summary.commissionThisMonth, summary.currency)} marketplace commission.
                </dd>
              </div>
              <div className="rounded-lg border border-border px-3 py-2">
                <dt className="text-muted">Last 30 days</dt>
                <dd className="font-medium">
                  {summary.pricesSaved} prices saved, {summary.booked} booked, {summary.completed} completed
                </dd>
                <dd className="text-muted">
                  {share(summary.pricesSaved, summary.booked) ? `${share(summary.pricesSaved, summary.booked)} of saved prices were booked. ` : ""}
                  {summary.cancelled} cancelled.
                </dd>
              </div>
            </dl>
          </Card>
        ) : null}

        {onboarding ? (
          <Card>
            <h2 className="text-base font-semibold">Getting ready for customers</h2>
            <ol className="mt-3 grid gap-2">
              {onboarding.steps.map((step) => (
                <li key={step.key} className="flex flex-wrap items-center justify-between gap-x-3 rounded-lg border border-border px-3 py-1">
                  <Link href={onboardingStepHref(providerId, step.key)} className="inline-flex min-h-11 items-center font-medium text-primary underline">
                    {step.title}
                  </Link>
                  <StatusBadge status={step.done ? "Done" : "Not done yet"} tone={step.done ? "positive" : "attention"} />
                </li>
              ))}
            </ol>
            {onboarding.serviceArea ? <p className="mt-3 text-sm text-muted">Service area: {formatServiceArea(onboarding.serviceArea)}.</p> : null}
            {workspace.status === "Draft" ? (
              <div className="mt-4 border-t border-border pt-4">
                <SubmitForReviewForm providerId={providerId} canSubmit={onboarding.canSubmit} />
              </div>
            ) : null}
          </Card>
        ) : (
          <Card>
            <h2 className="text-base font-semibold">Setup and verification</h2>
            <p className="mt-2 text-sm text-muted">Only the owner of this business can change its setup and verification details.</p>
          </Card>
        )}

        <Card>
          <h2 className="text-base font-semibold">Storefront</h2>
          <p className="mt-2 break-all text-sm">Storefront address: /provider/{workspace.slug}</p>
          {workspace.status === "Active" ? (
            <div className="mt-3">
              <ButtonLink href={`/provider/${workspace.slug}`} variant="secondary">
                View your storefront
              </ButtonLink>
            </div>
          ) : (
            <p className="mt-1 text-sm text-muted">Customers can open this address once your business is approved.</p>
          )}
        </Card>

        <Card>
          <h2 className="text-base font-semibold">Calendar and bookings</h2>
          <p className="mt-2 text-sm text-muted">Your working hours, time off, upcoming jobs and online payments.</p>
          <div className="mt-3">
            <ButtonLink href={`/business/${providerId}/calendar`} variant="secondary">
              Open calendar
            </ButtonLink>
          </div>
        </Card>

        {requestsEnabled() ? (
          <Card>
            <h2 className="text-base font-semibold">Requests from customers</h2>
            <p className="mt-2 text-sm text-muted">Jobs customers nearby have described. Send a price and win the booking.</p>
            <div className="mt-3">
              <ButtonLink href={`/business/${providerId}/opportunities`} variant="secondary">
                See requests
              </ButtonLink>
            </div>
          </Card>
        ) : null}

        {dealsEnabled() ? (
          <Card>
            <h2 className="text-base font-semibold">Deals</h2>
            <p className="mt-2 text-sm text-muted">Take a percentage off one of your services for a limited time. Customers see it with every price.</p>
            <div className="mt-3">
              <ButtonLink href={`/business/${providerId}/deals`} variant="secondary">
                Manage deals
              </ButtonLink>
            </div>
          </Card>
        ) : null}

        <Card>
          <h2 className="text-base font-semibold">Services</h2>
          <p className="mt-2 text-sm text-muted">What you offer, how long it takes and what it costs.</p>
          <div className="mt-3">
            <ButtonLink href={`/business/${providerId}/services`} variant="secondary">
              Manage services
            </ButtonLink>
          </div>
        </Card>
      </div>
    </Page>
  );
}
