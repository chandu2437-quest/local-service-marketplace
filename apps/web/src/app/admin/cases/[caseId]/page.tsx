import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { caseStatusLabel, caseStatusTone, formatDateTime } from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { ResolveCaseForm, StaffCaseMessageForm, TakeCaseButton } from "@/components/admin/operations-forms";
import { NoAdminAccess } from "@/components/admin/shared";
import { BackLink, noticeText } from "@/components/business/shared";
import { CaseThread } from "@/components/support/case-thread";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { getCaseForStaff } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Support case (admin)" };

const notices = {
  taken: "The case is yours now.",
  replied: "Reply sent. The person who reported is told by email.",
  noted: "Internal note added.",
  resolved: "Case resolved. The person who reported is told by email.",
};

export default function AdminCasePage(props: PageProps<"/admin/cases/[caseId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the case" />}>
      <AdminCase {...props} />
    </Suspense>
  );
}

async function AdminCase({ params, searchParams }: PageProps<"/admin/cases/[caseId]">) {
  const { caseId } = await params;
  const here = `/admin/cases/${caseId}`;
  const user = await requireUser(here);
  const supportCase = isPlatformStaff(user) ? await loadOrNoAccess(() => getCaseForStaff(caseId, here)) : null;
  if (!supportCase)
    return (
      <Page title="Support case">
        <NoAdminAccess />
      </Page>
    );
  const notice = noticeText(notices, (await searchParams).notice);
  const open = supportCase.status !== "Resolved";
  // Staff never handle a complaint they made themselves as a customer or a provider.
  const own = supportCase.openedByUserId === user.id && supportCase.openedAs !== "Staff";

  return (
    <Page title={`Case ${supportCase.reference}`}>
      <BackLink href="/admin/cases">Support cases</BackLink>
      <div className="grid max-w-3xl gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <Card className="grid gap-4">
          <div className="flex flex-wrap items-center gap-2">
            <StatusBadge status={caseStatusLabel(supportCase.status)} tone={caseStatusTone(supportCase.status)} />
            {supportCase.overdue ? <StatusBadge status="Overdue" tone="critical" /> : null}
          </div>
          <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
            <dt className="text-muted">Booking</dt>
            <dd>
              <Link href={`/admin/bookings/${supportCase.bookingId}?case=${supportCase.id}`} className="font-medium text-primary underline">
                {supportCase.bookingReference}
              </Link>
              : {supportCase.serviceName} with {supportCase.providerName}
            </dd>
            <dt className="text-muted">Reported by</dt>
            <dd className="font-medium">
              {supportCase.openedByName} ({supportCase.openedByEmail}), as {supportCase.openedAs.toLowerCase()}
            </dd>
            <dt className="text-muted">Answer due</dt>
            <dd className="font-medium">
              {formatDateTime(supportCase.dueAtUtc)}
              {supportCase.firstRespondedAtUtc ? `, answered ${formatDateTime(supportCase.firstRespondedAtUtc)}` : ""}
            </dd>
            <dt className="text-muted">Handled by</dt>
            <dd className="font-medium">{supportCase.ownerName ?? "Nobody yet"}</dd>
          </dl>
          {open && !own ? (
            <div className="flex flex-wrap gap-3">
              <TakeCaseButton caseId={supportCase.id} mine={supportCase.ownerUserId === user.id} />
              <ButtonLink href={`/admin/bookings/${supportCase.bookingId}?case=${supportCase.id}`} variant="secondary">
                Open the booking{user.platformRole === "Admin" ? " to refund or settle it" : ""}
              </ButtonLink>
            </div>
          ) : null}
          {own ? <p className="text-sm text-muted">You reported this yourself, so another member of staff has to handle it.</p> : null}
        </Card>

        <section aria-labelledby="thread-heading">
          <h2 id="thread-heading" className="mb-3 text-base font-semibold">
            What was said
          </h2>
          <CaseThread supportCase={supportCase} forStaff />
        </section>

        {open && !own ? (
          <>
            <Card>
              <h2 className="text-base font-semibold">Reply or add a note</h2>
              <div className="mt-3">
                <StaffCaseMessageForm caseId={supportCase.id} />
              </div>
            </Card>
            <Card>
              <h2 className="text-base font-semibold">Resolve</h2>
              <div className="mt-3">
                <ResolveCaseForm caseId={supportCase.id} />
              </div>
            </Card>
          </>
        ) : null}
      </div>
    </Page>
  );
}
