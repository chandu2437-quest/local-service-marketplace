import { fieldKind, type FormValues, type InputField } from "@/business-objects/price-rules";
import { previewInput } from "@/business-objects/scope-inputs";
import { CheckboxField, SelectField, TextField } from "@/components/ui/form";

/**
 * The questions that scope a job, drawn from the category's schema (nothing here knows
 * about a particular kind of service). Inputs are named so the answers travel in the page address.
 */
export function ScopeFields({ fields, values, errors = {} }: { fields: InputField[]; values: FormValues; errors?: Record<string, string[]> }) {
  return (
    <>
      {fields
        .filter((field) => field.key)
        .map((field) => {
          const key = field.key!;
          const name = previewInput.field(key);
          const label = `${field.label ?? key}${field.required || fieldKind(field) === "flag" ? "" : " (optional)"}`;
          const hint = field.helpText ?? undefined;
          switch (fieldKind(field)) {
            case "flag":
              return <CheckboxField key={key} label={label} name={name} hint={hint} defaultChecked={Boolean(values[name])} errors={errors[name]} />;
            case "choice":
              return (
                <SelectField
                  key={key}
                  label={label}
                  name={name}
                  hint={hint}
                  placeholder={field.required ? undefined : "No preference"}
                  options={(field.options ?? []).map((option) => ({ value: option.value ?? "", label: option.label ?? option.value ?? "" }))}
                  defaultValue={values[name] ?? ""}
                  errors={errors[name]}
                />
              );
            case "number":
              return (
                <TextField
                  key={key}
                  label={label}
                  name={name}
                  hint={hint}
                  inputMode={field.type === "integer" ? "numeric" : "decimal"}
                  defaultValue={values[name] ?? ""}
                  errors={errors[name]}
                />
              );
            default:
              return <TextField key={key} label={label} name={name} hint={hint} defaultValue={values[name] ?? ""} errors={errors[name]} />;
          }
        })}
    </>
  );
}

/** The current answers as hidden inputs, so another form on the page carries the same scope. */
export function ScopeHiddenInputs({ values }: { values: FormValues }) {
  return (
    <>
      {Object.entries(values).map(([name, value]) => (
        <input key={name} type="hidden" name={name} value={value} />
      ))}
    </>
  );
}
