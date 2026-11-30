"use client";

import { useActionState } from "react";
import { Button } from "@/components/ui/button";
import { DevMailboxLink } from "@/components/ui/dev-mailbox-link";
import { FormError, TextField } from "@/components/ui/form";
import {
  completeEnrollment,
  disableTwoStep,
  sendSecurityCode,
  startEmailEnrollment,
  type FormState,
  type TwoStepMethod,
} from "@/managers/auth-actions";

const initialState: FormState = {};

/** The code step that turns two-step sign-in on, for either method. */
export function CompleteEnrollmentForm({ method, hint }: { method: TwoStepMethod; hint: string }) {
  const [state, action, pending] = useActionState(completeEnrollment, initialState);
  return (
    <form action={action} aria-busy={pending} className="mt-4 grid max-w-xs gap-4" noValidate>
      <input type="hidden" name="method" value={method} />
      <FormError message={state.error} />
      <TextField
        label={method === "email" ? "Code from your email" : "Authenticator code"}
        name="code"
        inputMode="numeric"
        autoComplete="one-time-code"
        required
        hint={hint}
        errors={state.fieldErrors?.code}
      />
      <Button type="submit" disabled={pending}>
        {pending ? "Checking…" : "Turn on two-step sign-in"}
      </Button>
    </form>
  );
}

/** Email method: first send a code, then confirm it. */
export function EmailEnrollment({ email, showMailbox }: { email: string; showMailbox: boolean }) {
  const [state, action, pending] = useActionState(startEmailEnrollment, initialState);
  return (
    <div>
      <form action={action} aria-busy={pending} className="mt-3 grid gap-2">
        <FormError message={state.error} />
        <Button type="submit" variant="secondary" disabled={pending} className="justify-self-start">
          {pending ? "Sending…" : state.codeSent ? "Send a new code" : "Email me a code"}
        </Button>
        <p role="status" className="min-h-5 text-sm text-muted">
          {state.codeSent ? `We sent a code to ${email}.` : ""}
        </p>
      </form>
      {state.codeSent ? (
        <>
          {showMailbox ? <DevMailboxLink email={email} /> : null}
          <CompleteEnrollmentForm method="email" hint="The 6-digit code we just emailed you. It works for a few minutes." />
        </>
      ) : null}
    </div>
  );
}

/** Turning two-step sign-in off needs the password and a current code (or a recovery code). */
export function DisableTwoStepForm({ method, email, showMailbox }: { method: TwoStepMethod; email: string; showMailbox: boolean }) {
  const [state, action, pending] = useActionState(disableTwoStep, initialState);
  const [sendState, sendAction, sending] = useActionState(sendSecurityCode, initialState);
  return (
    <div className="mt-4 grid max-w-sm gap-4">
      {method === "email" ? (
        <form action={sendAction} aria-busy={sending} className="grid gap-2">
          <FormError message={sendState.error} />
          <Button type="submit" variant="secondary" disabled={sending} className="justify-self-start">
            {sending ? "Sending…" : sendState.codeSent ? "Send a new code" : "Email me a code"}
          </Button>
          <p role="status" className="min-h-5 text-sm text-muted">
            {sendState.codeSent ? `We sent a code to ${email}.` : ""}
          </p>
          {sendState.codeSent && showMailbox ? <DevMailboxLink email={email} /> : null}
        </form>
      ) : null}
      <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
        <FormError message={state.error} />
        <TextField label="Password" name="password" type="password" autoComplete="current-password" required errors={state.fieldErrors?.password} />
        <TextField
          label="Code"
          name="code"
          autoComplete="one-time-code"
          required
          hint={
            method === "email"
              ? "A code from your email, or one of your recovery codes."
              : "A code from your authenticator app, or one of your recovery codes."
          }
          errors={state.fieldErrors?.code}
        />
        <Button type="submit" variant="secondary" disabled={pending} className="justify-self-start">
          {pending ? "Turning off…" : "Turn off two-step sign-in"}
        </Button>
      </form>
    </div>
  );
}
