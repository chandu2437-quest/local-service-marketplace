import Link from "next/link";
import type { ReactNode } from "react";
import { adminSections } from "@/business-objects/operations";
import { ButtonLink } from "@/components/ui/button";
import { EmptyState } from "@/components/ui/states";

/** The sections of the admin console. The current one is marked for assistive technology, not only by colour. */
export function AdminNav({ current }: { current: string }) {
  return (
    <nav aria-label="Admin console sections" className="mb-6 flex flex-wrap gap-x-1 gap-y-1 border-b border-border pb-2">
      {adminSections.map((section) => {
        const active = section.href === current;
        return (
          <Link
            key={section.href}
            href={section.href}
            aria-current={active ? "page" : undefined}
            className={`inline-flex min-h-11 items-center rounded-lg px-3 text-sm font-medium ${
              active ? "bg-surface text-foreground underline underline-offset-4" : "text-primary hover:bg-surface"
            }`}
          >
            {section.label}
          </Link>
        );
      })}
    </nav>
  );
}

export function NoAdminAccess() {
  return (
    <EmptyState
      title="You don't have access to the admin console"
      description="This area is for platform administrators and support staff."
      action={<ButtonLink href="/">Go to home</ButtonLink>}
    />
  );
}

/** A table that scrolls sideways on small screens; focusable so keyboard users can scroll it. */
export function AdminTable({ label, caption, minWidth = "40rem", head, children }: { label: string; caption: string; minWidth?: string; head: string[]; children: ReactNode }) {
  return (
    <div role="region" aria-label={label} tabIndex={0} className="overflow-x-auto rounded-xl border border-border">
      <table className="w-full text-left text-sm" style={{ minWidth }}>
        <caption className="sr-only">{caption}</caption>
        <thead className="bg-surface text-muted">
          <tr>
            {head.map((title) => (
              <th key={title} scope="col" className="px-4 py-3 font-medium">
                {title}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  );
}

export const adminLink = "inline-flex min-h-11 items-center font-medium text-primary underline";

/** A choice of views as links; the chosen one is marked. */
export function FilterLinks({ label, options, current }: { label: string; options: { href: string; label: string }[]; current: string }) {
  return (
    <nav aria-label={label} className="flex flex-wrap gap-2">
      {options.map((option) => (
        <Link
          key={option.href}
          href={option.href}
          aria-current={option.href === current ? "true" : undefined}
          className={`inline-flex min-h-11 items-center rounded-full border px-4 text-sm font-medium ${
            option.href === current ? "border-primary bg-primary text-primary-foreground" : "border-border text-foreground hover:bg-surface"
          }`}
        >
          {option.label}
        </Link>
      ))}
    </nav>
  );
}
