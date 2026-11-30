"use client";

import { useActionState } from "react";
import { Button } from "@/components/ui/button";
import { FormError, TextField } from "@/components/ui/form";
import { confirmEmail, resendEmailConfirmation, type FormState } from "@/managers/auth-actions";

const initialState: FormState = {};

export function ConfirmEmailForm({ email, next, justSent }: { email: string; next: string; justSent: boolean }) {
  const [state, action, pending] = useActionState(confirmEmail, initialState);
  const [resendState, resendAction, resending] = useActionState(resendEmailConfirmation, initialState);
  const sent = resendState.codeSent || justSent;

  return (
    <div className="grid max-w-md gap-6">
      <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
        <input type="hidden" name="next" value={next} />
        <FormError message={state.error} />
        <TextField
          label="Email"
          name="email"
          type="email"
          autoComplete="email"
          required
          defaultValue={state.values?.email ?? email}
          readOnly={email.length > 0}
        />
        <TextField
          label="Confirmation code"
          name="code"
          inputMode="numeric"
          autoComplete="one-time-code"
          required
          hint="The 6-digit code we emailed you. It works for a few minutes."
          errors={state.fieldErrors?.code}
        />
        <Button type="submit" disabled={pending}>
          {pending ? "Checking…" : "Confirm email"}
        </Button>
      </form>

      <form action={resendAction} aria-busy={resending} className="grid gap-2">
        <input type="hidden" name="email" value={email} />
        <p role="status" className="min-h-5 text-sm text-muted">
          {resendState.codeSent ? "If that address has an account waiting to be confirmed, we sent a new code." : sent ? `We sent a code to ${email}.` : ""}
        </p>
        <FormError message={resendState.error} />
        <Button type="submit" variant="secondary" disabled={resending || email.length === 0} className="justify-self-start">
          {resending ? "Sending…" : "Send a new code"}
        </Button>
      </form>
    </div>
  );
}
