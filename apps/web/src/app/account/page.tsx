import type { Metadata } from "next";
import { Suspense } from "react";
import { isPlatformStaff, roleLabel } from "@/business-objects/user";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { requireUser } from "@/managers/auth-manager";
import { requestsEnabled } from "@/managers/request-manager";

export const metadata: Metadata = { title: "Your account" };

export default function AccountPage() {
  return (
    <Page icon="user" tone="teal" title="Your account">
      <Suspense
        fallback={
          <LoadingRegion label="Loading your account">
            <Skeleton className="h-40" />
          </LoadingRegion>
        }
      >
        <Account />
      </Suspense>
    </Page>
  );
}

async function Account() {
  const user = await requireUser("/account");
  const businessCount = user.memberships.length;
  return (
    <div className="grid gap-4 md:grid-cols-2">
      <Card>
        <h2 className="text-base font-semibold">Profile</h2>
        <dl className="mt-3 grid gap-3 text-sm">
          <div>
            <dt className="text-muted">Name</dt>
            <dd className="font-medium">{user.displayName}</dd>
          </div>
          <div>
            <dt className="text-muted">Email</dt>
            <dd className="break-all font-medium">{user.email}</dd>
          </div>
        </dl>
      </Card>
      <Card>
        <h2 className="text-base font-semibold">What you can do</h2>
        <ul className="mt-3 grid gap-2 text-sm">
          <li>Book services and post requests as a customer.</li>
          <li>
            {businessCount === 0
              ? "You are not part of a business yet."
              : `You belong to ${businessCount} ${businessCount === 1 ? "business" : "businesses"}.`}
          </li>
          {isPlatformStaff(user) ? <li>Platform role: {roleLabel(user.platformRole)}.</li> : null}
          <li>Two-step sign-in is {user.hasMfa ? "on" : "off"} for this session.</li>
        </ul>
        <div className="mt-4 flex flex-wrap gap-2">
          <ButtonLink href="/account/bookings" variant="secondary">
            Your bookings
          </ButtonLink>
          {requestsEnabled() ? (
            <ButtonLink href="/account/requests" variant="secondary">
              Your requests
            </ButtonLink>
          ) : null}
          <ButtonLink href="/account/support" variant="secondary">
            Your reports
          </ButtonLink>
          <ButtonLink href="/business" variant="secondary">
            Your businesses
          </ButtonLink>
          <ButtonLink href="/account/security" variant="secondary">
            Two-step sign-in
          </ButtonLink>
          {isPlatformStaff(user) ? (
            <ButtonLink href="/admin" variant="secondary">
              Admin console
            </ButtonLink>
          ) : null}
        </div>
      </Card>
    </div>
  );
}
