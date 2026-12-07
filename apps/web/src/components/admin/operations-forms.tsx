"use client";

import { useActionState } from "react";
import { emptyActionState, type ActionState } from "@/business-objects/form-state";
import { caseOutcomes } from "@/business-objects/operations";
import { FormMessages } from "@/components/business/forms";
import { Button } from "@/components/ui/button";
import { RadioGroupField, SelectField, TextAreaField, TextField } from "@/components/ui/form";
import {
  addStaffCaseMessage,
  completeBookingAsStaff,
  decideRefund,
  refundBooking,
  resolveCase,
  retryDeadLetter,
  runReconciliation,
  takeCase,
} from "@/managers/operations-actions";

type Action = (previous: ActionState, formData: FormData) => Promise<ActionState>;

/** One button that runs a server action with hidden values and shows any failure beside it. */
function ActionButton({
  action,
  hidden = {},
  label,
  pendingLabel,
  variant = "secondary",
  ariaLabel,
}: {
  action: Action;
  hidden?: Record<string, string>;
  label: string;
  pendingLabel: string;
  variant?: "primary" | "secondary";
  ariaLabel?: string;
}) {
  const [state, formAction, pending] = useActionState(action, emptyActionState);
  return (
    <form action={formAction} aria-busy={pending} className="grid gap-2">
      {Object.entries(hidden).map(([name, value]) => (
        <input key={name} type="hidden" name={name} value={value} />
      ))}
      <FormMessages state={state} />
      <Button type="submit" variant={variant} disabled={pending} aria-label={ariaLabel} className="justify-self-start">
        {pending ? pendingLabel : label}
      </Button>
    </form>
  );
}

export function TakeCaseButton({ caseId, mine }: { caseId: string; mine: boolean }) {
  if (mine) return null;
  return <ActionButton action={takeCase} hidden={{ caseId }} label="Take this case" pendingLabel="Taking…" variant="primary" />;
}

/** A reply the person who reported reads (and is emailed about), or a note only staff see. */
export function StaffCaseMessageForm({ caseId }: { caseId: string }) {
  const [state, action, pending] = useActionState(addStaffCaseMessage, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="caseId" value={caseId} />
      <FormMessages state={state} />
      <RadioGroupField
        legend="Who is this for?"
        name="audience"
        defaultValue={state.values?.audience ?? "opener"}
        options={[
          { value: "opener", label: "The person who reported", description: "They are emailed that support replied." },
          { value: "staff", label: "Staff only", description: "An internal note. The person who reported never sees it." },
        ]}
      />
      <TextAreaField label="Message" name="body" rows={4} required maxLength={2000} defaultValue={state.values?.body ?? ""} errors={state.fieldErrors?.body} />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Add to case"}
      </Button>
    </form>
  );
}

export function ResolveCaseForm({ caseId }: { caseId: string }) {
  const [state, action, pending] = useActionState(resolveCase, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="caseId" value={caseId} />
      <FormMessages state={state} />
      <SelectField
        label="How did it end?"
        name="outcome"
        required
        placeholder="Choose an outcome"
        options={caseOutcomes}
        defaultValue={state.values?.outcome ?? ""}
        errors={state.fieldErrors?.outcome}
      />
      <TextAreaField
        label="What was decided"
        name="resolution"
        rows={4}
        required
        maxLength={2000}
        hint="The person who reported reads this. Resolving closes the case."
        defaultValue={state.values?.resolution ?? ""}
        errors={state.fieldErrors?.resolution}
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Resolving…" : "Resolve case"}
      </Button>
    </form>
  );
}

/** Refund part or all of a booking. The note says when a second admin is needed. */
export function RefundForm({
  bookingId,
  caseId,
  returnTo,
  refundable,
  thresholdNote,
}: {
  bookingId: string;
  caseId?: string;
  returnTo: string;
  refundable: string;
  thresholdNote: string;
}) {
  const [state, action, pending] = useActionState(refundBooking, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="bookingId" value={bookingId} />
      <input type="hidden" name="returnTo" value={returnTo} />
      {caseId ? <input type="hidden" name="caseId" value={caseId} /> : null}
      <FormMessages state={state} />
      <TextField
        label="Amount to refund"
        name="amount"
        inputMode="decimal"
        required
        hint={`Up to ${refundable}. ${thresholdNote}`}
        defaultValue={state.values?.amount ?? ""}
        errors={state.fieldErrors?.amount}
        className="max-w-xs"
      />
      <TextAreaField
        label="Reason"
        name="reason"
        rows={3}
        required
        maxLength={500}
        hint="Required. It is recorded in the audit log."
        defaultValue={state.values?.reason ?? ""}
        errors={state.fieldErrors?.reason}
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Refunding…" : "Refund"}
      </Button>
    </form>
  );
}

/** Approve a waiting refund, or reject it with a reason. */
export function RefundDecisionForm({ refundId, returnTo, subject }: { refundId: string; returnTo: string; subject: string }) {
  const [state, action, pending] = useActionState(decideRefund, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-3" noValidate>
      <input type="hidden" name="refundId" value={refundId} />
      <input type="hidden" name="returnTo" value={returnTo} />
      <FormMessages state={state} />
      <TextField
        label={`Reason, if you reject (${subject})`}
        name="reason"
        maxLength={500}
        defaultValue={state.values?.reason ?? ""}
        errors={state.fieldErrors?.reason}
      />
      <div className="flex flex-wrap gap-3">
        <Button type="submit" name="decision" value="approve" disabled={pending} aria-label={`Approve refund ${subject}`}>
          Approve and refund
        </Button>
        <Button type="submit" name="decision" value="reject" variant="secondary" disabled={pending} aria-label={`Reject refund ${subject}`}>
          Reject
        </Button>
      </div>
    </form>
  );
}

export function RunReconciliationButton() {
  return <ActionButton action={runReconciliation} label="Check the books now" pendingLabel="Checking…" variant="primary" />;
}

export function CompleteBookingForm({ bookingId }: { bookingId: string }) {
  const [state, action, pending] = useActionState(completeBookingAsStaff, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-3" noValidate>
      <input type="hidden" name="bookingId" value={bookingId} />
      <FormMessages state={state} />
      <TextField
        label="Reason for marking it completed"
        name="reason"
        required
        maxLength={500}
        hint="Use this when the job was done but the provider never closed it."
        defaultValue={state.values?.reason ?? ""}
        errors={state.fieldErrors?.reason}
      />
      <Button type="submit" variant="secondary" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Mark as completed"}
      </Button>
    </form>
  );
}

export function RetryDeadLetterButton({ eventId, subject }: { eventId: string; subject: string }) {
  return <ActionButton action={retryDeadLetter} hidden={{ eventId }} label="Try again" pendingLabel="Queuing…" ariaLabel={`Try again: ${subject}`} />;
}
