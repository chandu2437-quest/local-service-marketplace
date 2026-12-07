import { useId, type ComponentProps, type ReactNode } from "react";

type FieldProps = { label: string; name: string; errors?: string[]; hint?: string };

const controlClass = (invalid: boolean) =>
  `mt-1 block min-h-11 w-full rounded-lg border bg-background px-3 text-base ${invalid ? "border-critical" : "border-border"}`;

/**
 * Shared frame for a labelled control: a visible label, an optional hint and an inline error,
 * with the hint and error linked to the control for screen readers. Ids are generated because
 * Next.js keeps earlier pages in the document, where a repeated id would break the label.
 */
function Field({
  label,
  errors,
  hint,
  className = "",
  children,
}: Omit<FieldProps, "name"> & { className?: string; children: (control: { id: string; invalid: boolean; describedBy?: string }) => ReactNode }) {
  const id = useId();
  const errorId = `${id}-error`;
  const hintId = `${id}-hint`;
  const invalid = (errors?.length ?? 0) > 0;
  const describedBy = [invalid ? errorId : null, hint ? hintId : null].filter(Boolean).join(" ") || undefined;
  return (
    <div className={className}>
      <label htmlFor={id} className="block text-sm font-medium">
        {label}
      </label>
      {children({ id, invalid, describedBy })}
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

/** Labelled text input with inline error. */
export function TextField({ label, errors, hint, className, ...props }: Omit<ComponentProps<"input">, "id"> & FieldProps) {
  return (
    <Field label={label} errors={errors} hint={hint} className={className}>
      {({ id, invalid, describedBy }) => (
        <input id={id} aria-invalid={invalid || undefined} aria-describedby={describedBy} className={controlClass(invalid)} {...props} />
      )}
    </Field>
  );
}

/** Labelled multi-line text input, matching TextField. */
export function TextAreaField({ label, errors, hint, className, rows = 4, ...props }: Omit<ComponentProps<"textarea">, "id"> & FieldProps) {
  return (
    <Field label={label} errors={errors} hint={hint} className={className}>
      {({ id, invalid, describedBy }) => (
        <textarea
          id={id}
          rows={rows}
          aria-invalid={invalid || undefined}
          aria-describedby={describedBy}
          className={`${controlClass(invalid)} py-2`}
          {...props}
        />
      )}
    </Field>
  );
}

/** Labelled drop-down, matching TextField. */
export function SelectField({
  label,
  errors,
  hint,
  className,
  options,
  placeholder,
  ...props
}: Omit<ComponentProps<"select">, "id" | "children"> & FieldProps & { options: { value: string; label: string }[]; placeholder?: string }) {
  return (
    <Field label={label} errors={errors} hint={hint} className={className}>
      {({ id, invalid, describedBy }) => (
        // After a submit React resets a form to its defaults, but a select keeps its first option
        // unless it is created anew: the key makes a failed attempt show what was chosen.
        <select
          key={String(props.defaultValue ?? "")}
          id={id}
          aria-invalid={invalid || undefined}
          aria-describedby={describedBy}
          className={controlClass(invalid)}
          {...props}
        >
          {placeholder ? <option value="">{placeholder}</option> : null}
          {options.map((option) => (
            <option key={option.value} value={option.value}>
              {option.label}
            </option>
          ))}
        </select>
      )}
    </Field>
  );
}

/** Checkbox with its label beside it. The whole row is the touch target. */
export function CheckboxField({
  label,
  hint,
  errors,
  className = "",
  ...props
}: Omit<ComponentProps<"input">, "id" | "type"> & FieldProps) {
  const id = useId();
  const invalid = (errors?.length ?? 0) > 0;
  const describedBy = [invalid ? `${id}-error` : null, hint ? `${id}-hint` : null].filter(Boolean).join(" ") || undefined;
  return (
    <div className={className}>
      <label htmlFor={id} className="flex min-h-11 cursor-pointer items-center gap-3 text-sm font-medium">
        <input id={id} type="checkbox" aria-invalid={invalid || undefined} aria-describedby={describedBy} className="size-5 shrink-0 accent-primary" {...props} />
        <span>{label}</span>
      </label>
      {hint ? (
        <p id={`${id}-hint`} className="text-sm text-muted">
          {hint}
        </p>
      ) : null}
      {invalid ? (
        <p id={`${id}-error`} className="text-sm text-critical">
          {errors!.join(" ")}
        </p>
      ) : null}
    </div>
  );
}

/** One choice from a short list, each with an optional description. */
export function RadioGroupField({
  legend,
  name,
  options,
  defaultValue,
  errors,
  required,
}: {
  legend: string;
  name: string;
  options: { value: string; label: string; description?: string }[];
  defaultValue?: string;
  errors?: string[];
  required?: boolean;
}) {
  const id = useId();
  const invalid = (errors?.length ?? 0) > 0;
  return (
    <fieldset aria-describedby={invalid ? `${id}-error` : undefined}>
      <legend className="text-sm font-medium">{legend}</legend>
      <div className="mt-1 grid gap-2">
        {options.map((option, index) => (
          <label
            key={option.value}
            htmlFor={`${id}-${index}`}
            className="flex min-h-11 cursor-pointer items-start gap-3 rounded-lg border border-border bg-background px-3 py-3 has-checked:border-primary has-checked:bg-surface"
          >
            <input
              id={`${id}-${index}`}
              type="radio"
              name={name}
              value={option.value}
              defaultChecked={option.value === defaultValue}
              required={required}
              aria-describedby={option.description ? `${id}-${index}-description` : undefined}
              className="mt-0.5 size-5 shrink-0 accent-primary"
            />
            <span>
              <span className="block text-sm font-semibold">{option.label}</span>
              {option.description ? (
                <span id={`${id}-${index}-description`} className="block text-sm text-muted">
                  {option.description}
                </span>
              ) : null}
            </span>
          </label>
        ))}
      </div>
      {invalid ? (
        <p id={`${id}-error`} className="mt-1 text-sm text-critical">
          {errors!.join(" ")}
        </p>
      ) : null}
    </fieldset>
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

/** Problems that do not belong to one input, listed at the top of a form and announced immediately. */
export function ErrorSummary({ messages }: { messages?: string[] }) {
  if (!messages || messages.length === 0) return null;
  return (
    <div role="alert" className="rounded-lg border border-critical/30 bg-critical-surface px-4 py-3 text-sm text-critical">
      <p className="font-semibold">Check the following:</p>
      <ul className="mt-1 list-disc pl-5">
        {messages.map((message, index) => (
          <li key={index}>{message}</li>
        ))}
      </ul>
    </div>
  );
}

/** Confirmation after something was saved, announced politely. */
export function Notice({ children }: { children: ReactNode }) {
  return (
    <p role="status" className="rounded-lg border border-positive/30 bg-positive-surface px-4 py-3 text-sm text-positive">
      {children}
    </p>
  );
}
