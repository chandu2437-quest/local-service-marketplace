import type { ComponentProps } from "react";

/**
 * Labelled text input with inline error. The label is always visible, the error is linked
 * to the field for screen readers, and the hint explains constraints before a mistake.
 */
export function TextField({
  label,
  name,
  errors,
  hint,
  className = "",
  ...props
}: Omit<ComponentProps<"input">, "id"> & { label: string; name: string; errors?: string[]; hint?: string }) {
  const errorId = `${name}-error`;
  const hintId = `${name}-hint`;
  const invalid = (errors?.length ?? 0) > 0;
  return (
    <div className={className}>
      <label htmlFor={name} className="block text-sm font-medium">
        {label}
      </label>
      <input
        id={name}
        name={name}
        aria-invalid={invalid || undefined}
        aria-describedby={[invalid ? errorId : null, hint ? hintId : null].filter(Boolean).join(" ") || undefined}
        className={`mt-1 block min-h-11 w-full rounded-lg border bg-background px-3 text-base ${invalid ? "border-critical" : "border-border"}`}
        {...props}
      />
      {hint ? (
        <p id={hintId} className="mt-1 text-sm text-muted">
          {hint}
        </p>
      ) : null}
      {invalid ? (
        <p id={errorId} className="mt-1 text-sm text-critical">
          {errors!.join(" ")}
        </p>
      ) : null}
    </div>
  );
}

/** Form-level error, announced immediately. */
export function FormError({ message }: { message?: string }) {
  if (!message) return null;
  return (
    <p role="alert" className="rounded-lg border border-critical/30 bg-critical-surface px-4 py-3 text-sm text-critical">
      {message}
    </p>
  );
}
