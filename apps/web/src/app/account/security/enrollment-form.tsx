"use client";

import { useActionState } from "react";
import { Button } from "@/components/ui/button";
import { FormError, TextField } from "@/components/ui/form";
import { completeMfaEnrollment, type FormState } from "@/managers/auth-actions";

const initialState: FormState = {};

export function EnrollmentForm() {
  const [state, action, pending] = useActionState(completeMfaEnrollment, initialState);
  return (
    <form action={action} aria-busy={pending} className="mt-4 grid max-w-xs gap-4" noValidate>
      <FormError message={state.error} />
      <TextField
        label="Authenticator code"
        name="code"
        inputMode="numeric"
        autoComplete="one-time-code"
        required
        hint="The 6-digit code your app shows for Local Services."
        errors={state.fieldErrors?.code}
      />
      <Button type="submit" disabled={pending}>
        {pending ? "Checking…" : "Turn on two-step sign-in"}
      </Button>
    </form>
  );
}
