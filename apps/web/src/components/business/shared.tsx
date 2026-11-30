import Link from "next/link";
import { ButtonLink } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { EmptyState } from "@/components/ui/states";

/** Shown when the API says the signed-in person may not see or manage this business. */
export function NoBusinessAccess({ title = "Your business" }: { title?: string }) {
  return (
    <Page title={title}>
      <EmptyState
        title="You don't have access to this business"
        description="Only the owner can manage this. If you think this is a mistake, ask the business owner or sign in with a different account."
        action={<ButtonLink href="/business">Go to your businesses</ButtonLink>}
      />
    </Page>
  );
}

/** Link back up one level, sized as a touch target. */
export function BackLink({ href, children }: { href: string; children: React.ReactNode }) {
  return (
    <p className="mb-4">
      <Link href={href} className="inline-flex min-h-11 items-center text-sm font-medium text-primary underline">
        <span aria-hidden="true" className="mr-1">
          ←
        </span>
        {children}
      </Link>
    </p>
  );
}

/** Picks the confirmation to show after a redirect, from the `notice` query value. */
export function noticeText(notices: Record<string, string>, notice: string | string[] | undefined): string | undefined {
  return typeof notice === "string" ? notices[notice] : undefined;
}
