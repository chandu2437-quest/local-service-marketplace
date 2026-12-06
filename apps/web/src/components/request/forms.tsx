"use client";

import { useActionState } from "react";
import { emptyActionState, type ActionState } from "@/business-objects/form-state";
import { Button } from "@/components/ui/button";
import { ErrorSummary, FormError, SelectField, TextAreaField, TextField } from "@/components/ui/form";
import {
  acceptOffer,
  declineOffer,
  dismissOpportunity,
  postRequest,
  releaseOffer,
  sendOffer,
  withdrawOffer,
  withdrawRequest,
} from "@/managers/request-actions";

type Action = (previous: ActionState, formData: FormData) => Promise<ActionState>;

function Messages({ state }: { state: ActionState }) {
  return (
    <>
      <FormError message={state.error} />
      <ErrorSummary messages={state.summary} />
    </>
  );
}

/** A single button that runs a server action with hidden values, showing any failure beside it. */
function ActionButton({
  action,
  hidden,
  label,
  pendingLabel,
  variant = "secondary",
  ariaLabel,
}: {
  action: Action;
  hidden: Record<string, string>;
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
      <Messages state={state} />
      <Button type="submit" variant={variant} disabled={pending} aria-label={ariaLabel} className="justify-self-start">
        {pending ? pendingLabel : label}
      </Button>
    </form>
  );
}

/** Post a request: what is needed, roughly where, and optionally when and for how much. */
export function RequestForm({
  categories,
  defaultCategoryId,
  defaultLocation,
  today,
}: {
  categories: { value: string; label: string }[];
  defaultCategoryId?: string;
  defaultLocation?: string;
  today: string;
}) {
  const [state, action, pending] = useActionState(postRequest, emptyActionState);
  const values = state.values ?? {};
  const errors = state.fieldErrors ?? {};
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <Messages state={state} />
      <SelectField
        label="What do you need?"
        name="categoryId"
        options={categories}
        placeholder="Choose a service"
        defaultValue={values.categoryId ?? defaultCategoryId ?? ""}
        errors={errors.categoryId}
        required
      />
      <TextAreaField
        label="Describe the job"
        name="description"
        rows={5}
        defaultValue={values.description ?? ""}
        errors={errors.description}
        hint="Say what needs doing, how big the job is and anything unusual. Do not include your name, phone number or address."
        required
      />
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField
          label="ZIP code or city"
          name="location"
          autoComplete="postal-code"
          defaultValue={values.location ?? defaultLocation ?? ""}
          errors={errors.location}
          hint="Providers see this area only."
          required
        />
        <TextField
          label="Preferred day (optional)"
          name="preferredDate"
          type="date"
          min={today}
          defaultValue={values.preferredDate ?? ""}
          errors={errors.preferredDate}
        />
      </div>
      <fieldset className="grid gap-4 sm:grid-cols-2">
        <legend className="mb-2 text-sm font-medium">Your budget (optional)</legend>
        <TextField label="From ($)" name="budgetMin" inputMode="decimal" defaultValue={values.budgetMin ?? ""} errors={errors.budgetMin} />
        <TextField label="Up to ($)" name="budgetMax" inputMode="decimal" defaultValue={values.budgetMax ?? ""} errors={errors.budgetMax} />
      </fieldset>
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Publishing…" : "Publish request"}
      </Button>
    </form>
  );
}

export function WithdrawRequestButton({ requestId }: { requestId: string }) {
  return <ActionButton action={withdrawRequest} hidden={{ requestId }} label="Withdraw request" pendingLabel="Withdrawing…" />;
}

/** What the consumer can do with one offer. `subject` (the provider's name) tells several sets of buttons apart. */
export function OfferActions({ requestId, offerId, subject, mode }: { requestId: string; offerId: string; subject: string; mode: "choose" | "release" }) {
  const hidden = { requestId, offerId };
  return mode === "choose" ? (
    <div className="flex flex-wrap items-start gap-3">
      <ActionButton action={acceptOffer} hidden={hidden} label="Accept offer" pendingLabel="Accepting…" variant="primary" ariaLabel={`Accept offer from ${subject}`} />
      <ActionButton action={declineOffer} hidden={hidden} label="Decline" pendingLabel="Declining…" ariaLabel={`Decline offer from ${subject}`} />
    </div>
  ) : (
    <ActionButton action={releaseOffer} hidden={hidden} label="Choose a different offer" pendingLabel="Releasing…" ariaLabel={`Release offer from ${subject}`} />
  );
}

/** A business owner's offer on a request. */
export function OfferForm({
  providerId,
  requestId,
  services,
  defaultValidUntil,
  today,
  lastDay,
}: {
  providerId: string;
  requestId: string;
  services: { value: string; label: string }[];
  defaultValidUntil: string;
  today: string;
  lastDay: string;
}) {
  const [state, action, pending] = useActionState(sendOffer, emptyActionState);
  const values = state.values ?? {};
  const errors = state.fieldErrors ?? {};
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <input type="hidden" name="requestId" value={requestId} />
      <Messages state={state} />
      <SelectField
        label="Which of your services is this?"
        name="serviceId"
        options={services}
        defaultValue={values.serviceId ?? services[0]?.value ?? ""}
        errors={errors.serviceId}
        required
      />
      <div className="grid gap-4 sm:grid-cols-3">
        <TextField
          label="Your price ($)"
          name="amount"
          inputMode="decimal"
          defaultValue={values.amount ?? ""}
          errors={errors.amount}
          hint="The whole price the customer pays."
          required
        />
        <TextField
          label="Hours needed (optional)"
          name="durationHours"
          inputMode="decimal"
          defaultValue={values.durationHours ?? ""}
          errors={errors.durationHours}
          hint="Leave empty to use the service's usual length."
        />
        <TextField
          label="Offer valid until"
          name="validUntil"
          type="date"
          min={today}
          max={lastDay}
          defaultValue={values.validUntil ?? defaultValidUntil}
          errors={errors.validUntil}
          required
        />
      </div>
      <TextAreaField label="What is included" name="included" rows={3} defaultValue={values.included ?? ""} errors={errors.included} required />
      <TextAreaField label="What is not included (optional)" name="exclusions" rows={2} defaultValue={values.exclusions ?? ""} errors={errors.exclusions} />
      <p className="text-sm text-muted">Once the customer accepts, the offer cannot be changed. Sending offers is free during the pilot.</p>
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Sending…" : "Send offer"}
      </Button>
    </form>
  );
}

export function WithdrawOfferButton({ providerId, requestId, offerId }: { providerId: string; requestId: string; offerId: string }) {
  return <ActionButton action={withdrawOffer} hidden={{ providerId, requestId, offerId }} label="Withdraw offer" pendingLabel="Withdrawing…" />;
}

export function DismissOpportunityButton({ providerId, requestId, subject }: { providerId: string; requestId: string; subject: string }) {
  return (
    <ActionButton action={dismissOpportunity} hidden={{ providerId, requestId }} label="Not interested" pendingLabel="Dismissing…" ariaLabel={`Not interested in ${subject}`} />
  );
}
