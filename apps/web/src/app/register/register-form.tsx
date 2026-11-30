"use client";

import Link from "next/link";
import { useActionState, useState, type FormEvent } from "react";
import { passwordMinLength, signUpProblems, type SignUpValues } from "@/business-objects/account-validation";
import { Button } from "@/components/ui/button";
import { FormError, TextField } from "@/components/ui/form";
import { PasswordField } from "@/components/ui/password-field";
import { register, type FormState } from "@/managers/auth-actions";

const initialState: FormState = {};
type Field = keyof SignUpValues;

export function RegisterForm({ next }: { next: string }) {
  const [state, action, pending] = useActionState(register, initialState);
  const [values, setValues] = useState<SignUpValues>({ displayName: "", email: "", password: "", confirmPassword: "" });
  // A field is checked once it has been left, and all fields once the form has been submitted.
  const [touched, setTouched] = useState<Partial<Record<Field, boolean>>>({});
  const [edited, setEdited] = useState<Partial<Record<Field, boolean>>>({});

  const problems = signUpProblems(values);
  // After the server answers, its message for a field stands until that field is changed.
  const errorsFor = (field: Field) => (touched[field] ? problems[field] : undefined) ?? (edited[field] ? undefined : state.fieldErrors?.[field]);

  const bind = (field: Field) => ({
    name: field,
    value: values[field],
    onChange: (event: { target: { value: string } }) => {
      setValues((current) => ({ ...current, [field]: event.target.value }));
      setEdited((current) => ({ ...current, [field]: true }));
    },
    onBlur: () => setTouched((current) => ({ ...current, [field]: true })),
    errors: errorsFor(field),
  });

  function onSubmit(event: FormEvent<HTMLFormElement>) {
    setTouched({ displayName: true, email: true, password: true, confirmPassword: true });
    if (Object.keys(problems).length === 0) {
      setEdited({});
      return; // the server action runs and checks everything again
    }
    event.preventDefault();
    // Move to the first field that needs attention.
    const first = (["displayName", "email", "password", "confirmPassword"] as const).find((field) => problems[field]);
    event.currentTarget.querySelector<HTMLInputElement>(`[name="${first}"]`)?.focus();
  }

  return (
    <form action={action} onSubmit={onSubmit} aria-busy={pending} className="grid max-w-md gap-4" noValidate>
      <input type="hidden" name="next" value={next} />
      <FormError message={state.error} />
      <TextField label="Your name" autoComplete="name" required {...bind("displayName")} />
      <TextField label="Email" type="email" autoComplete="email" required hint="We will email you a code to confirm this address." {...bind("email")} />
      <PasswordField
        label="Password"
        autoComplete="new-password"
        required
        hint={`At least ${passwordMinLength} characters. A few unrelated words work well. Avoid common passwords and your own name or email.`}
        {...bind("password")}
      />
      <PasswordField label="Confirm password" autoComplete="new-password" required {...bind("confirmPassword")} />
      <Button type="submit" disabled={pending}>
        {pending ? "Creating account…" : "Create account"}
      </Button>
      <p className="text-sm text-muted">
        Already have an account?{" "}
        <Link href={`/sign-in?next=${encodeURIComponent(next)}`} className="font-medium text-primary underline">
          Sign in
        </Link>
      </p>
    </form>
  );
}
