import type { Metadata } from "next";
import { Suspense } from "react";
import { safeNextPath } from "@/business-objects/navigation";
import { DevMailboxLink } from "@/components/ui/dev-mailbox-link";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { env } from "@/config/env";
import { ConfirmEmailForm } from "./confirm-email-form";

export const metadata: Metadata = { title: "Confirm your email" };

export default function ConfirmEmailPage({ searchParams }: PageProps<"/confirm-email">) {
  return (
    <Page icon="mail" tone="sky" title="Confirm your email" intro="Enter the code we emailed you. This shows the address is yours before you can sign in.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading form">
            <Skeleton className="h-64 max-w-md" />
          </LoadingRegion>
        }
      >
        <ConfirmEmailPanel searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function ConfirmEmailPanel({ searchParams }: Pick<PageProps<"/confirm-email">, "searchParams">) {
  const params = await searchParams;
  const email = (typeof params.email === "string" ? params.email : "").trim().slice(0, 320);
  return (
    <div className="grid gap-6">
      <ConfirmEmailForm email={email} next={safeNextPath(params.next)} justSent={params.sent === "1"} />
      {env().appEnv === "development" && email ? (
        <div className="max-w-md">
          <DevMailboxLink email={email} />
        </div>
      ) : null}
    </div>
  );
}
