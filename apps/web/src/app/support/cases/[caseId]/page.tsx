import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { caseStatusLabel, caseStatusTone } from "@/business-objects/operations";
import { BackLink, noticeText } from "@/components/business/shared";
import { CaseThread } from "@/components/support/case-thread";
import { CaseMessageForm } from "@/components/support/forms";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { getMyCase } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Your report" };

const notices = {
  opened: "Thank you. Our support team has your report and will answer here and by email.",
  sent: "Your message was added.",
};

const explanations = {
  Open: "Our support team has your report and will answer soon.",
  InProgress: "A member of our support team is looking into it.",
  Resolved: "This report is resolved. If the problem is not solved, report it again from the booking.",
};

export default function CasePage(props: PageProps<"/support/cases/[caseId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your report" />}>
      <CaseDetails {...props} />
    </Suspense>
  );
}

async function CaseDetails({ params, searchParams }: PageProps<"/support/cases/[caseId]">) {
  const { caseId } = await params;
  const supportCase = await getMyCase(caseId, `/support/cases/${caseId}`);
  if (!supportCase) notFound();
  const notice = noticeText(notices, (await searchParams).notice);

  return (
    <Page title={`Report ${supportCase.reference}`}>
      <BackLink href="/account/support">Your reports</BackLink>
      <div className="grid max-w-2xl gap-4">
        {notice ? <Notice>{notice}</Notice> : null}
        <Card className="grid gap-3">
          <div className="flex flex-wrap items-center gap-2">
            <StatusBadge status={caseStatusLabel(supportCase.status)} tone={caseStatusTone(supportCase.status)} />
            <p className="text-sm">{explanations[supportCase.status]}</p>
          </div>
          <p className="text-sm">
            About booking{" "}
            {supportCase.openedAs === "Consumer" ? (
              <Link href={`/bookings/${supportCase.bookingId}`} className="font-medium text-primary underline">
                {supportCase.bookingReference}
              </Link>
            ) : (
              <span className="font-medium">{supportCase.bookingReference}</span>
            )}
            : {supportCase.serviceName} with {supportCase.providerName}
          </p>
        </Card>
        <section aria-labelledby="thread-heading">
          <h2 id="thread-heading" className="mb-3 text-base font-semibold">
            What was said
          </h2>
          <CaseThread supportCase={supportCase} />
        </section>
        {supportCase.status !== "Resolved" ? (
          <Card>
            <CaseMessageForm caseId={supportCase.id} />
          </Card>
        ) : null}
      </div>
    </Page>
  );
}
