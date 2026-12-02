"use client";

import { useActionState } from "react";
import { emptyActionState } from "@/business-objects/form-state";
import { Button } from "@/components/ui/button";
import { FormError, TextField } from "@/components/ui/form";
import { setLocation } from "@/managers/discovery-actions";

/** Asks for a ZIP code or city (never an address) and comes back to `next` once it is recognised. */
export function LocationForm({ next, current, submitLabel = "Use this location" }: { next: string; current?: string; submitLabel?: string }) {
  const [state, action, pending] = useActionState(setLocation, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid max-w-md gap-3" noValidate>
      <input type="hidden" name="next" value={next} />
      <FormError message={state.error} />
      <TextField
        label="ZIP code or city"
        name="location"
        autoComplete="postal-code"
        hint="For example 75038 or Irving. We only ask for your address when you book."
        defaultValue={state.values?.location ?? current ?? ""}
        errors={state.fieldErrors?.location}
        required
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Checking…" : submitLabel}
      </Button>
    </form>
  );
}
