"use client";

import Link from "next/link";
import { useActionState } from "react";
import { Button } from "@/components/ui/button";
import { FormError, TextField } from "@/components/ui/form";
import { register, type FormState } from "@/managers/auth-actions";

const initialState: FormState = {};

export function RegisterForm({ next }: { next: string }) {
  const [state, action, pending] = useActionState(register, initialState);
  return (
    <form action={action} aria-busy={pending} className="grid max-w-md gap-4" noValidate>
      <input type="hidden" name="next" value={next} />
      <FormError message={state.error} />
      <TextField
        label="Your name"
        name="displayName"
        autoComplete="name"
        required
        defaultValue={state.values?.displayName}
        errors={state.fieldErrors?.displayName}
      />
      <TextField
        label="Email"
        name="email"
        type="email"
        autoComplete="email"
        required
        defaultValue={state.values?.email}
        errors={state.fieldErrors?.email}
      />
      <TextField
        label="Password"
        name="password"
        type="password"
        autoComplete="new-password"
        required
        hint="At least 12 characters. A few unrelated words work well."
        errors={state.fieldErrors?.password}
      />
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
