import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { brandName } from "@/business-objects/brand";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { env } from "@/config/env";
import { beginAuthenticatorSetup, getTwoStepStatus, pendingRecoveryCodes } from "@/managers/account-manager";
import { requireUser } from "@/managers/auth-manager";
import { CompleteEnrollmentForm, DisableTwoStepForm, EmailEnrollment } from "./two-step-forms";

export const metadata: Metadata = { title: "Two-step sign-in" };

const path = "/account/security";

export default function SecurityPage() {
  return (
    <Page icon="shield" tone="violet" title="Two-step sign-in" intro="Protect your account with a second step after your password: a code from an authenticator app or from your email.">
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
  const user = await requireUser(path);
  // Recovery codes that have not been acknowledged yet must be seen before anything else.
  if (await pendingRecoveryCodes()) redirect(`${path}/recovery-codes`);

  const status = await getTwoStepStatus(path);
  const showMailbox = env().appEnv === "development";

  if (status.enabled) {
    const method = status.method === "email" ? "email" : "authenticator";
    const codesLeft = Number(status.recoveryCodesLeft);
    return (
      <div className="grid gap-4">
        <Card>
          <div className="flex items-center gap-2">
            <h2 className="text-base font-semibold">Two-step sign-in</h2>
            <StatusBadge status="On" tone="positive" />
          </div>
          <dl className="mt-3 grid gap-3 text-sm">
            <div>
              <dt className="text-muted">Second step</dt>
              <dd className="font-medium">{method === "email" ? `A code emailed to ${user.email}` : "A code from your authenticator app"}</dd>
            </div>
            <div>
              <dt className="text-muted">Recovery codes left</dt>
              <dd className="font-medium">
                {codesLeft} of 8{codesLeft <= 2 ? ". Turn two-step sign-in off and on again to get a new set." : ""}
              </dd>
            </div>
          </dl>
          <div className="mt-4">
            <ButtonLink href="/account" variant="secondary">
              Back to your account
            </ButtonLink>
          </div>
        </Card>
        <Card>
          <h2 className="text-base font-semibold">Turn off two-step sign-in</h2>
          <p className="mt-1 text-sm text-muted">Your account will be protected by your password only. You will sign in again afterwards.</p>
          <DisableTwoStepForm method={method} email={user.email} showMailbox={showMailbox} />
        </Card>
      </div>
    );
  }

  const authenticator = await beginAuthenticatorSetup(path);
  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <Card>
        <h2 className="text-base font-semibold">Use an authenticator app</h2>
        <p className="mt-1 text-sm text-muted">Most secure. Works without email or mobile signal.</p>
        {authenticator ? (
          <>
            <ol className="mt-3 grid list-decimal gap-3 pl-5 text-sm">
              <li>Open an authenticator app such as Google Authenticator, Microsoft Authenticator or 1Password.</li>
              <li>
                Scan this QR code, or type the setup key below it.
                {/* eslint-disable-next-line @next/next/no-img-element -- an inline data URI, nothing to optimise */}
                <img src={authenticator.qrDataUri} alt="QR code to add this account to an authenticator app" width={176} height={176} className="mt-2 rounded-lg border border-border bg-white p-1" />
                <code data-testid="setup-key" className="mt-2 block break-all rounded-lg bg-surface px-3 py-2 font-mono text-base tracking-wider">
                  {authenticator.sharedKey.replace(/(.{4})/g, "$1 ").trim()}
                </code>
              </li>
              <li>Enter the 6-digit code the app shows.</li>
            </ol>
            <CompleteEnrollmentForm method="authenticator" hint={`The 6-digit code your app shows for ${brandName}.`} />
          </>
        ) : null}
      </Card>
      <Card>
        <h2 className="text-base font-semibold">Get codes by email</h2>
        <p className="mt-1 text-sm text-muted">
          We email a code to {user.email} every time you sign in. Simpler, but only as safe as your email account.
        </p>
        <EmailEnrollment email={user.email} showMailbox={showMailbox} />
      </Card>
    </div>
  );
}
