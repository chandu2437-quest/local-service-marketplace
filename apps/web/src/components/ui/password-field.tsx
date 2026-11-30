"use client";

import { useId, useState, type ComponentProps } from "react";

/**
 * Password input with a show/hide button inside the box, so a typo can be seen before it
 * locks someone out. Same labelling and error wiring as TextField.
 */
export function PasswordField({
  label,
  errors,
  hint,
  className = "",
  ...props
}: Omit<ComponentProps<"input">, "id" | "type"> & { label: string; name: string; errors?: string[]; hint?: string }) {
  const id = useId();
  const [visible, setVisible] = useState(false);
  const invalid = (errors?.length ?? 0) > 0;
  const describedBy = [invalid ? `${id}-error` : null, hint ? `${id}-hint` : null].filter(Boolean).join(" ") || undefined;
  return (
    <div className={className}>
      <label htmlFor={id} className="block text-sm font-medium">
        {label}
      </label>
      <div className="relative mt-1">
        <input
          id={id}
          type={visible ? "text" : "password"}
          aria-invalid={invalid || undefined}
          aria-describedby={describedBy}
          // Room on the right so typed text never runs under the button.
          className={`block min-h-11 w-full rounded-lg border bg-background pl-3 pr-12 text-base ${invalid ? "border-critical" : "border-border"}`}
          {...props}
        />
        <button
          type="button"
          aria-label={`${visible ? "Hide" : "Show"} ${label.toLowerCase()}`}
          aria-pressed={visible}
          aria-controls={id}
          onClick={() => setVisible((shown) => !shown)}
          className="absolute inset-y-0 right-0 grid w-11 place-items-center rounded-r-lg text-muted hover:text-foreground"
        >
          <EyeIcon crossed={visible} />
        </button>
      </div>
      {hint ? (
        <p id={`${id}-hint`} className="mt-1 text-sm text-muted">
          {hint}
        </p>
      ) : null}
      {invalid ? (
        <ul id={`${id}-error`} className="mt-1 grid gap-0.5 text-sm text-critical">
          {errors!.map((message) => (
            <li key={message}>{message}</li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

/** An eye; crossed out while the password is visible (pressing it hides the password again). */
function EyeIcon({ crossed }: { crossed: boolean }) {
  return (
    <svg aria-hidden="true" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
      <path d="M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7-10-7-10-7Z" />
      <circle cx="12" cy="12" r="3" />
      {crossed ? <path d="M4 4l16 16" /> : null}
    </svg>
  );
}
