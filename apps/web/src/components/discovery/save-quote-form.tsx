"use client";

import { useActionState, type ReactNode } from "react";
import { emptyActionState } from "@/business-objects/form-state";
import { Button } from "@/components/ui/button";
import { ErrorSummary, FormError } from "@/components/ui/form";
import { saveQuote } from "@/managers/discovery-actions";

/** Saves the price being shown. `children` are hidden inputs carrying the service, answers and add-ons. */
export function SaveQuoteForm({ children }: { children: ReactNode }) {
  const [state, action, pending] = useActionState(saveQuote, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-3">
      {children}
      <FormError message={state.error} />
      <ErrorSummary messages={state.summary} />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Save this price"}
      </Button>
    </form>
  );
}
