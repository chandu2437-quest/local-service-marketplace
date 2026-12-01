import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { pendingRecoveryCodes } from "@/managers/account-manager";
import { acknowledgeRecoveryCodes } from "@/managers/auth-actions";
import { requireUser } from "@/managers/auth-manager";

export const metadata: Metadata = { title: "Your recovery codes" };

export default function RecoveryCodesPage() {
  return (
    <Page icon="shield" tone="amber" title="Save your recovery codes" intro="Two-step sign-in is now on. These codes are the only way back in if you lose your second step.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading recovery codes">
            <Skeleton className="h-64" />
          </LoadingRegion>
        }
      >
        <RecoveryCodes />
      </Suspense>
    </Page>
  );
}

async function RecoveryCodes() {
  await requireUser("/account/security");
  const codes = await pendingRecoveryCodes();
  if (!codes) redirect("/account/security"); // already acknowledged, or the 10-minute window passed

  return (
    <Card className="max-w-xl">
      <h2 className="text-base font-semibold">Recovery codes</h2>
      <ul aria-label="Recovery codes" className="mt-3 grid grid-cols-2 gap-2 font-mono text-base">
        {codes.map((code) => (
          <li key={code} className="rounded-lg bg-surface px-3 py-2 text-center tracking-wider">
            {code}
          </li>
        ))}
      </ul>
      <ul className="mt-4 grid list-disc gap-1 pl-5 text-sm text-muted">
        <li>Each code works once, in place of your usual code.</li>
        <li>Keep them somewhere safe, such as a password manager or a printed copy.</li>
        <li>We cannot show them again after you leave this page.</li>
      </ul>
      <form action={acknowledgeRecoveryCodes} className="mt-4">
        <Button type="submit">I have saved these codes</Button>
      </form>
      <p className="mt-2 text-sm text-muted">You will sign in again with your password and a code.</p>
    </Card>
  );
}
