import Link from "next/link";

/** Local preview only: emails are not really sent, so point to where they can be read. */
export function DevMailboxLink({ email }: { email: string }) {
  return (
    <p className="rounded-lg border border-dashed border-border bg-surface px-4 py-3 text-sm text-muted">
      Local preview: emails are not really sent.{" "}
      <Link href={`/dev/mailbox?to=${encodeURIComponent(email)}`} target="_blank" className="font-medium text-primary underline">
        Open the sandbox mailbox for {email}
      </Link>
    </p>
  );
}
