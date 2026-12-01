import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { safeNextPath } from "@/business-objects/navigation";
import { Page } from "@/components/ui/page";
import { env } from "@/config/env";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { listDemoAccounts } from "@/managers/account-manager";
import { getCurrentUser } from "@/managers/auth-manager";
import { SignInForm } from "./sign-in-form";

export const metadata: Metadata = { title: "Sign in" };

export default function SignInPage({ searchParams }: PageProps<"/sign-in">) {
  return (
    <Page icon="lock" tone="teal" title="Sign in">
      <Suspense
        fallback={
          <LoadingRegion label="Loading sign-in">
            <Skeleton className="h-64 max-w-md" />
          </LoadingRegion>
        }
      >
        <SignInPanel searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function SignInPanel({ searchParams }: Pick<PageProps<"/sign-in">, "searchParams">) {
  const params = await searchParams;
  const next = safeNextPath(params.next);
  if (await getCurrentUser()) redirect(next);

  // Sample accounts are a convenience; sign-in still works if they cannot be loaded.
  const demo = await listDemoAccounts().catch(() => null);
  const notices: Record<string, string> = {
    "two-step-on": "Two-step sign-in is on. Sign in again with your password and a code.",
    "two-step-off": "Two-step sign-in is off. Sign in again with your password.",
    "email-confirmed": "Your email is confirmed. You can sign in now.",
  };
  const notice = typeof params.notice === "string" ? notices[params.notice] : undefined;
  return (
    <>
      {notice ? (
        <p role="status" className="mb-6 rounded-lg border border-positive/30 bg-positive-surface px-4 py-3 text-sm text-positive">
          {notice}
        </p>
      ) : null}
      <SignInForm next={next} demo={demo} showMailbox={env().appEnv === "development"} />
    </>
  );
}
