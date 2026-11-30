import type { Metadata } from "next";
import { Suspense } from "react";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { beginMfaEnrollment } from "@/managers/account-manager";
import { requireUser } from "@/managers/auth-manager";
import { EnrollmentForm } from "./enrollment-form";

export const metadata: Metadata = { title: "Two-step sign-in" };

export default function SecurityPage() {
  return (
    <Page title="Two-step sign-in" intro="Protect your account with a code from an authenticator app in addition to your password.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading security settings">
            <Skeleton className="h-56" />
          </LoadingRegion>
        }
      >
        <Security />
      </Suspense>
    </Page>
  );
}

async function Security() {
  await requireUser("/account/security");
  const enrollment = await beginMfaEnrollment("/account/security");

  if (!enrollment)
    return (
      <Card>
        <div className="flex items-center gap-2">
          <h2 className="text-base font-semibold">Two-step sign-in</h2>
          <StatusBadge status="On" tone="positive" />
        </div>
        <p className="mt-2 text-sm text-muted">Your account asks for an authenticator code every time you sign in.</p>
        <div className="mt-4">
          <ButtonLink href="/account" variant="secondary">
            Back to your account
          </ButtonLink>
        </div>
      </Card>
    );

  return (
    <Card>
      <h2 className="text-base font-semibold">Set up your authenticator app</h2>
      <ol className="mt-3 grid list-decimal gap-3 pl-5 text-sm">
        <li>Open an authenticator app such as Google Authenticator, Microsoft Authenticator or 1Password.</li>
        <li>
          Add an account using this setup key:
          <code className="mt-1 block break-all rounded-lg bg-surface px-3 py-2 font-mono text-base tracking-wider">
            {enrollment.sharedKey.replace(/(.{4})/g, "$1 ").trim()}
          </code>
          <a href={enrollment.authenticatorUri} className="mt-1 inline-block font-medium text-primary underline">
            Or open it in an authenticator app on this device
          </a>
        </li>
        <li>Enter the 6-digit code the app shows.</li>
      </ol>
      <EnrollmentForm />
    </Card>
  );
}
