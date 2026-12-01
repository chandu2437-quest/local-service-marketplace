import type { ReactNode } from "react";
import { IconTile } from "@/components/ui/icons";

/** Shown when a list has nothing in it yet. Always offer a next step through `action`. */
export function EmptyState({ title, description, action }: { title: string; description?: string; action?: ReactNode }) {
  return (
    <div className="rounded-xl border border-dashed border-border bg-background/70 px-4 py-10 text-center">
      <IconTile name="inbox" tone="sky" motion="pop" className="mx-auto mb-3" />
      <h2 className="text-base font-semibold">{title}</h2>
      {description ? <p className="mx-auto mt-1 max-w-md text-sm text-muted">{description}</p> : null}
      {action ? <div className="mt-4 flex justify-center">{action}</div> : null}
    </div>
  );
}

/** Shown when loading failed. Announced immediately to screen readers. */
export function ErrorState({ title = "We couldn't load this", description, action }: { title?: string; description?: string; action?: ReactNode }) {
  return (
    <div role="alert" className="rounded-xl border border-critical/30 bg-critical-surface px-4 py-6">
      <h2 className="text-base font-semibold text-critical">{title}</h2>
      <p className="mt-1 text-sm text-foreground">{description ?? "Something went wrong. Please try again."}</p>
      {action ? <div className="mt-4">{action}</div> : null}
    </div>
  );
}
