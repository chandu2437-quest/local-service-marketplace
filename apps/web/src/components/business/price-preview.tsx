"use client";

import { useActionState } from "react";
import { formatMoney } from "@/business-objects/money";
import { fieldKind, type InputField } from "@/business-objects/price-rules";
import { previewInput } from "@/business-objects/scope-inputs";
import { Button } from "@/components/ui/button";
import { CheckboxField, SelectField, TextField } from "@/components/ui/form";
import { Price } from "@/components/ui/price";
import { previewPrice, type PricePreviewState } from "@/managers/provider-actions";
import { FormMessages } from "./forms";

const initialState: PricePreviewState = {};

/**
 * Lets a provider try sample answers and see what a customer would pay. The price and its
 * breakdown come from the API's pricing engine; nothing is calculated here.
 */
export function PricePreview({
  providerId,
  serviceId,
  fields,
  addOns,
}: {
  providerId: string;
  serviceId: string;
  fields: InputField[];
  addOns: { key: string; label: string; amount: number | string; currency: string }[];
}) {
  const [state, action, pending] = useActionState(previewPrice, initialState);
  const values = state.values ?? {};
  const errors = state.fieldErrors ?? {};
  const breakdown = state.breakdown;

  return (
    <div className="grid gap-4">
      <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
        <input type="hidden" name="providerId" value={providerId} />
        <input type="hidden" name="serviceId" value={serviceId} />
        <FormMessages state={state} />
        <div className="grid gap-4 sm:grid-cols-2">
          {fields.map((field) => {
            const key = field.key!;
            const name = previewInput.field(key);
            const label = `${field.label ?? key}${field.required ? "" : " (optional)"}`;
            const hint = field.helpText ?? undefined;
            switch (fieldKind(field)) {
              case "flag":
                return <CheckboxField key={key} label={label} name={name} hint={hint} defaultChecked={Boolean(values[name])} errors={errors[name]} />;
              case "choice":
                return (
                  <SelectField
                    // Remounted with the answer so it survives the form reset after each preview.
                    key={`${key}:${values[name] ?? ""}`}
                    label={label}
                    name={name}
                    hint={hint}
                    placeholder="Choose one"
                    options={(field.options ?? []).map((option) => ({ value: option.value ?? "", label: option.label ?? option.value ?? "" }))}
                    defaultValue={values[name] ?? ""}
                    errors={errors[name]}
                  />
                );
              case "number":
                return <TextField key={key} label={label} name={name} hint={hint} inputMode="decimal" defaultValue={values[name] ?? ""} errors={errors[name]} />;
              default:
                return <TextField key={key} label={label} name={name} hint={hint} defaultValue={values[name] ?? ""} errors={errors[name]} />;
            }
          })}
        </div>
        {addOns.length > 0 ? (
          <fieldset>
            <legend className="text-sm font-semibold">Add-ons</legend>
            {addOns.map((addOn) => (
              <CheckboxField
                key={addOn.key}
                name={previewInput.addOn}
                value={addOn.key}
                label={`${addOn.label} (${formatMoney(addOn.amount, addOn.currency)})`}
                defaultChecked={Boolean(values[`${previewInput.addOn}.${addOn.key}`])}
              />
            ))}
          </fieldset>
        ) : null}
        <Button type="submit" variant="secondary" disabled={pending} className="justify-self-start">
          {pending ? "Working out the price…" : "Show price"}
        </Button>
      </form>

      <div aria-live="polite">
        {breakdown ? (
          <div className="rounded-xl border border-border">
            <table className="w-full text-left text-sm">
              <caption className="border-b border-border px-4 py-3 text-left text-base font-semibold">Price breakdown</caption>
              <tbody>
                {breakdown.lines.map((line) => (
                  <tr key={line.code} className="border-b border-border">
                    <th scope="row" className="px-4 py-2 font-normal">
                      {line.label}
                    </th>
                    <td className="px-4 py-2 text-right">
                      <Price amount={line.amount} currency={breakdown.currency} />
                    </td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr>
                  <th scope="row" className="px-4 py-3 font-semibold">
                    Total
                  </th>
                  <td className="px-4 py-3 text-right font-semibold">
                    <Price amount={breakdown.total} currency={breakdown.currency} />
                  </td>
                </tr>
              </tfoot>
            </table>
            {breakdown.minimumApplied ? (
              <p className="border-t border-border px-4 py-3 text-sm text-muted">
                These answers add up to <Price amount={breakdown.subtotal} currency={breakdown.currency} />, which is below your minimum
                charge, so the minimum charge applies.
              </p>
            ) : null}
          </div>
        ) : null}
      </div>
    </div>
  );
}
