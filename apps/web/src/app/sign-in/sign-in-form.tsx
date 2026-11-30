"use client";

import Link from "next/link";
import { useActionState, useState, type FormEvent } from "react";
import { signInProblems } from "@/business-objects/account-validation";
import { roleLabel, type PlatformRole } from "@/business-objects/user";
import { Button } from "@/components/ui/button";
import { DevMailboxLink } from "@/components/ui/dev-mailbox-link";
import { FormError, TextField } from "@/components/ui/form";
import { PasswordField } from "@/components/ui/password-field";
import { signIn, type FormState } from "@/managers/auth-actions";

export type DemoAccount = { email: string; displayName: string; platformRole: PlatformRole };

const initialState: FormState = {};

export function SignInForm({
  next,
  demo,
  showMailbox,
}: {
  next: string;
  demo: { password: string; accounts: DemoAccount[] } | null;
  showMailbox: boolean;
}) {
  const [state, action, pending] = useActionState(signIn, initialState);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [checked, setChecked] = useState(false);
  const emailValue = email || state.values?.email || "";
  const byEmail = state.codeMethod === "email";
  const problems = checked ? signInProblems({ email: emailValue, password }) : {};

  function onSubmit(event: FormEvent<HTMLFormElement>) {
    setChecked(true);
    const missing = signInProblems({ email: emailValue, password });
    if (Object.keys(missing).length === 0) return;
    event.preventDefault();
    event.currentTarget.querySelector<HTMLInputElement>(`[name="${missing.email ? "email" : "password"}"]`)?.focus();
  }

  return (
    <div className="grid gap-8 md:grid-cols-2">
      <form action={action} onSubmit={onSubmit} aria-busy={pending} className="grid content-start gap-4" noValidate>
        <input type="hidden" name="next" value={next} />
        <input type="hidden" name="codeMethod" value={state.codeMethod ?? ""} />
        <FormError message={state.error} />
        <TextField
          label="Email"
          name="email"
          type="email"
          autoComplete="username"
          required
          value={emailValue}
          onChange={(event) => setEmail(event.target.value)}
          errors={problems.email ?? state.fieldErrors?.email}
        />
        <PasswordField
          label="Password"
          name="password"
          autoComplete="current-password"
          required
          value={password}
          onChange={(event) => setPassword(event.target.value)}
          errors={problems.password ?? (password === "" ? state.fieldErrors?.password : undefined)}
        />
        {state.needsCode ? (
          <>
            <TextField
              label={byEmail ? "Code from your email" : "Authenticator code"}
              name="code"
              inputMode="numeric"
              autoComplete="one-time-code"
              autoFocus
              required
              hint={
                byEmail
                  ? "We emailed you a 6-digit code. You can also use one of your recovery codes."
                  : "Enter the 6-digit code from your authenticator app, or one of your recovery codes."
              }
            />
            {byEmail && state.codeSent ? (
              <p role="status" className="text-sm text-muted">
                We sent a code to {emailValue}. To get a new one, sign in again without a code.
              </p>
            ) : null}
            {byEmail && showMailbox && emailValue ? <DevMailboxLink email={emailValue} /> : null}
          </>
        ) : null}
        <Button type="submit" disabled={pending}>
          {pending ? "Signing in…" : "Sign in"}
        </Button>
        <p className="text-sm text-muted">
          New here?{" "}
          <Link href={`/register?next=${encodeURIComponent(next)}`} className="font-medium text-primary underline">
            Create an account
          </Link>
        </p>
      </form>

      {demo ? (
        <section aria-labelledby="sample-heading" className="rounded-xl border border-dashed border-border bg-surface p-4">
          <h2 id="sample-heading" className="text-base font-semibold">
            Sample accounts
          </h2>
          <p className="mt-1 text-sm text-muted">
            Local preview only. Choose one to fill in the form, then select Sign in. All of them use the password{" "}
            <code className="rounded bg-surface-strong px-1 py-0.5 text-foreground">{demo.password}</code>.
          </p>
          <ul className="mt-3 grid gap-2">
            {demo.accounts.map((account) => (
              <li key={account.email}>
                <button
                  type="button"
                  onClick={() => {
                    setEmail(account.email);
                    setPassword(demo.password);
                  }}
                  className="flex min-h-11 w-full flex-col items-start rounded-lg border border-border bg-background px-3 py-2 text-left hover:border-primary"
                >
                  <span className="text-sm font-semibold">{account.displayName}</span>
                  <span className="text-sm text-muted">
                    {account.platformRole === "None" ? account.email : `${roleLabel(account.platformRole)} · ${account.email}`}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </section>
      ) : null}
    </div>
  );
}
