"use client";

import { useActionState } from "react";
import { emptyActionState } from "@/business-objects/form-state";
import { caseKinds } from "@/business-objects/operations";
import { FormMessages } from "@/components/business/forms";
import { Button } from "@/components/ui/button";
import { SelectField, TextAreaField } from "@/components/ui/form";
import { addCaseMessage, openCase } from "@/managers/operations-actions";

/** Reports a problem with a booking to the support team. */
export function ReportProblemForm({ bookingId }: { bookingId: string }) {
  const [state, action, pending] = useActionState(openCase, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="bookingId" value={bookingId} />
      <FormMessages state={state} />
      <SelectField
        label="What is it about?"
        name="kind"
        required
        placeholder="Choose one"
        options={caseKinds}
        defaultValue={state.values?.kind ?? ""}
        errors={state.fieldErrors?.kind}
      />
      <TextAreaField
        label="What happened?"
        name="description"
        rows={6}
        required
        maxLength={2000}
        hint="Say what happened and what you would like us to do. Only our support team reads this."
        defaultValue={state.values?.description ?? ""}
        errors={state.fieldErrors?.description}
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Sending…" : "Send report"}
      </Button>
    </form>
  );
}

export function CaseMessageForm({ caseId }: { caseId: string }) {
  const [state, action, pending] = useActionState(addCaseMessage, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="caseId" value={caseId} />
      <FormMessages state={state} />
      <TextAreaField label="Add a message" name="body" rows={4} required maxLength={2000} defaultValue={state.values?.body ?? ""} errors={state.fieldErrors?.body} />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Sending…" : "Send message"}
      </Button>
    </form>
  );
}
