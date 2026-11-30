"use client";

import { useActionState, useState } from "react";
import { emptyActionState } from "@/business-objects/form-state";
import { fieldKind, priceInput, type FormValues, type InputField } from "@/business-objects/price-rules";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { TextAreaField, TextField } from "@/components/ui/form";
import { archiveService, publishService, saveService } from "@/managers/provider-actions";
import { FormMessages } from "./forms";

const lowerFirst = (text: string) => text.charAt(0).toLowerCase() + text.slice(1);

export type ServiceEditorProps = {
  providerId: string;
  /** Present when editing a saved service. */
  service?: { id: string; rowVersion: string };
  /** Used to look the category up again when a new service is saved. */
  categorySlug?: string;
  fields: InputField[];
  requiresQuote: boolean;
  initialValues: FormValues;
  initialAddOnRows: string[];
};

/** Create or edit a service. The pricing inputs are generated from the category's questions. */
export function ServiceEditor({ providerId, service, categorySlug, fields, requiresQuote, initialValues, initialAddOnRows }: ServiceEditorProps) {
  const [state, action, pending] = useActionState(saveService, emptyActionState);
  const values = state.values ?? initialValues;
  const errors = state.fieldErrors ?? {};
  const [rows, setRows] = useState(initialAddOnRows);
  const [nextRow, setNextRow] = useState(1);

  /** Props shared by every price box. */
  const price = (name: string) => ({ name, inputMode: "decimal" as const, defaultValue: values[name] ?? "", errors: errors[name] });

  return (
    <form action={action} aria-busy={pending} className="grid gap-6" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <input type="hidden" name="serviceId" value={service?.id ?? ""} />
      <input type="hidden" name="rowVersion" value={service?.rowVersion ?? ""} />
      <input type="hidden" name="categorySlug" value={categorySlug ?? ""} />
      <FormMessages state={state} />

      <section aria-labelledby="details-heading" className="grid gap-4">
        <h2 id="details-heading" className="text-lg font-semibold">
          Details
        </h2>
        <TextField label="Service name" name="name" required hint="For example, Standard home cleaning." defaultValue={values.name ?? ""} errors={errors.name} />
        <TextAreaField
          label="Description"
          name="description"
          hint="What is included, and anything customers should know before booking."
          defaultValue={values.description ?? ""}
          errors={errors.description}
        />
        <TextField
          label="Typical length (minutes)"
          name="durationMinutes"
          inputMode="numeric"
          required
          className="max-w-xs"
          defaultValue={values.durationMinutes ?? ""}
          errors={errors.durationMinutes}
        />
      </section>

      <section aria-labelledby="pricing-heading" className="grid gap-4">
        <h2 id="pricing-heading" className="text-lg font-semibold">
          Pricing
        </h2>
        {requiresQuote ? (
          <Card className="bg-surface">
            <p className="text-sm">
              Services in this category are priced by quote. Customers describe the job, and you reply with a price for it, so there
              are no prices to set here.
            </p>
          </Card>
        ) : (
          <>
            <p className="text-sm text-muted">
              Type prices in dollars, for example 45 or 45.50. The price a customer sees is the base price plus whatever applies to
              their answers below.
            </p>
            <div className="grid gap-4 sm:grid-cols-2">
              <TextField label="Base price ($)" required hint="Charged for every job." {...price(priceInput.base)} />
              <TextField label="Minimum charge ($) (optional)" hint="The least a job can cost, whatever the answers." {...price(priceInput.minimum)} />
            </div>

            {fields.map((field) => {
              const key = field.key!;
              const label = field.label ?? key;
              const kind = fieldKind(field);
              if (kind === "number") {
                const included = values[priceInput.included(key)];
                return (
                  <div key={key}>
                    {included ? <input type="hidden" name={priceInput.included(key)} value={included} /> : null}
                    <TextField
                      label={`Price per ${lowerFirst(label)} ($)`}
                      hint={
                        included
                          ? `Added for each one after the first ${included}, which the base price covers. Leave blank for no charge.`
                          : "Added for each one the customer asks for. Leave blank for no charge."
                      }
                      className="max-w-sm"
                      {...price(priceInput.unit(key))}
                    />
                  </div>
                );
              }
              if (kind === "flag")
                return (
                  <TextField
                    key={key}
                    label={`Extra charge for: ${lowerFirst(label)} ($)`}
                    hint="Added when the customer answers yes. Leave blank for no charge."
                    className="max-w-sm"
                    {...price(priceInput.flag(key))}
                  />
                );
              if (kind === "choice")
                return (
                  <fieldset key={key} className="rounded-xl border border-border p-4">
                    <legend className="px-1 text-sm font-semibold">{label}: price change for each choice</legend>
                    <p className="text-sm text-muted">
                      Leave blank for no change. Use a minus sign for a discount, for example -10.
                    </p>
                    <div className="mt-3 grid gap-4 sm:grid-cols-2">
                      {(field.options ?? []).map((option) => (
                        <TextField
                          key={option.value}
                          label={`${label}: ${option.label ?? option.value} ($)`}
                          {...price(priceInput.option(key, option.value!))}
                          inputMode="text"
                        />
                      ))}
                    </div>
                  </fieldset>
                );
              return null;
            })}

            <fieldset className="rounded-xl border border-border p-4">
              <legend className="px-1 text-sm font-semibold">Add-ons</legend>
              <p className="text-sm text-muted">Optional extras a customer can add, each with its own price.</p>
              <input type="hidden" name={priceInput.addOnRows} value={rows.join(",")} />
              {rows.length === 0 ? <p className="mt-3 text-sm">No add-ons yet.</p> : null}
              <ul className="mt-3 grid gap-4">
                {rows.map((row, index) => (
                  <li key={row} className="grid gap-3 rounded-lg bg-surface p-3 sm:grid-cols-[1fr_10rem_auto] sm:items-start">
                    <input type="hidden" name={priceInput.addOnKey(row)} value={values[priceInput.addOnKey(row)] ?? ""} />
                    <TextField
                      label={`Add-on ${index + 1} name`}
                      name={priceInput.addOnLabel(row)}
                      defaultValue={values[priceInput.addOnLabel(row)] ?? ""}
                      errors={errors[priceInput.addOnLabel(row)]}
                    />
                    <TextField label={`Add-on ${index + 1} price ($)`} {...price(priceInput.addOnPrice(row))} />
                    <Button type="button" variant="secondary" className="sm:mt-6" onClick={() => setRows(rows.filter((other) => other !== row))}>
                      Remove<span className="sr-only"> add-on {index + 1}</span>
                    </Button>
                  </li>
                ))}
              </ul>
              <Button
                type="button"
                variant="secondary"
                className="mt-3"
                onClick={() => {
                  setRows([...rows, `new${nextRow}`]);
                  setNextRow(nextRow + 1);
                }}
              >
                Add an add-on
              </Button>
            </fieldset>
          </>
        )}
      </section>

      <div>
        <Button type="submit" disabled={pending}>
          {pending ? "Saving…" : service ? "Save changes" : "Save service"}
        </Button>
      </div>
    </form>
  );
}

/** Publish or archive a saved service. Applies to the last saved version. */
export function ServiceStatusActions({ providerId, serviceId, status }: { providerId: string; serviceId: string; status: string }) {
  const [publishState, publish, publishing] = useActionState(publishService, emptyActionState);
  const [archiveState, archive, archiving] = useActionState(archiveService, emptyActionState);
  const hidden = (
    <>
      <input type="hidden" name="providerId" value={providerId} />
      <input type="hidden" name="serviceId" value={serviceId} />
    </>
  );
  return (
    <div className="grid gap-3">
      <FormMessages state={publishState} />
      <FormMessages state={archiveState} />
      <div className="flex flex-wrap gap-3">
        {status !== "Published" ? (
          <form action={publish} aria-busy={publishing}>
            {hidden}
            <Button type="submit" disabled={publishing}>
              {publishing ? "Publishing…" : "Publish"}
            </Button>
          </form>
        ) : null}
        {status !== "Archived" ? (
          <form action={archive} aria-busy={archiving}>
            {hidden}
            <Button type="submit" variant="secondary" disabled={archiving}>
              {archiving ? "Archiving…" : "Archive"}
            </Button>
          </form>
        ) : null}
      </div>
    </div>
  );
}
