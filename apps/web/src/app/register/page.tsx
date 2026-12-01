import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { safeNextPath } from "@/business-objects/navigation";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { getCurrentUser } from "@/managers/auth-manager";
import { RegisterForm } from "./register-form";

export const metadata: Metadata = { title: "Create an account" };

export default function RegisterPage({ searchParams }: PageProps<"/register">) {
  return (
    <Page icon="userPlus" tone="violet" title="Create an account" intro="One account lets you book services and, if you run a business, list it.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading form">
            <Skeleton className="h-72 max-w-md" />
          </LoadingRegion>
        }
      >
        <RegisterPanel searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function RegisterPanel({ searchParams }: Pick<PageProps<"/register">, "searchParams">) {
  const next = safeNextPath((await searchParams).next);
  if (await getCurrentUser()) redirect(next);
  return <RegisterForm next={next} />;
}
