import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { listSandboxEmails } from "@/managers/account-manager";

export const metadata: Metadata = { title: "Sandbox mailbox", robots: { index: false } };

/** Local preview only: shows what the sandbox email adapter stored instead of sending. */
export default function SandboxMailboxPage({ searchParams }: PageProps<"/dev/mailbox">) {
  return (
    <Page icon="inbox" tone="sky" title="Sandbox mailbox" intro="Emails in the local preview are stored here instead of being sent. Newest first.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading emails">
            <Skeleton className="h-40" />
          </LoadingRegion>
        }
      >
        <Mailbox searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Mailbox({ searchParams }: Pick<PageProps<"/dev/mailbox">, "searchParams">) {
  const to = (await searchParams).to;
  const address = (typeof to === "string" ? to : "").trim();
  const emails = await listSandboxEmails(address || "nobody@invalid.example");
  if (emails === null) notFound(); // the mailbox only exists in local development

  return (
    <div className="grid gap-4">
      <form action="/dev/mailbox" method="get" className="flex flex-wrap items-end gap-2">
        <div>
          <label htmlFor="mailbox-address" className="block text-sm font-medium">
            Email address
          </label>
          <input
            id="mailbox-address"
            name="to"
            type="email"
            defaultValue={address}
            required
            className="mt-1 block min-h-11 w-80 max-w-full rounded-lg border border-border bg-background px-3 text-base"
          />
        </div>
        <button type="submit" className="inline-flex min-h-11 items-center rounded-lg border border-border px-4 text-sm font-semibold hover:bg-surface">
          Show emails
        </button>
      </form>
      {emails.length === 0 ? (
        <EmptyState title={address ? "No emails for this address yet" : "Enter an address to see its emails"} />
      ) : (
        <ul className="grid gap-3">
          {emails.map((message, index) => (
            <li key={`${message.sentAtUtc}-${index}`}>
              <Card>
                <h2 className="text-base font-semibold">{message.subject}</h2>
                <p className="text-sm text-muted">
                  To {message.to} · {new Date(message.sentAtUtc).toLocaleString("en-US", { timeZone: "America/Chicago" })} (Central)
                </p>
                <p className="mt-2 whitespace-pre-wrap text-sm">{message.textBody}</p>
              </Card>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
