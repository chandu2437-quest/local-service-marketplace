"use client";

import { useActionState } from "react";
import { emptyActionState } from "@/business-objects/form-state";
import { ratingChoices } from "@/business-objects/growth";
import { FormMessages } from "@/components/business/forms";
import { Button } from "@/components/ui/button";
import { RadioGroupField, SelectField, TextAreaField, TextField } from "@/components/ui/form";
import { createDeal, createReview, endDeal, moderateReview } from "@/managers/growth-actions";

export function ReviewForm({ bookingId }: { bookingId: string }) {
  const [state, action, pending] = useActionState(createReview, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="bookingId" value={bookingId} />
      <FormMessages state={state} />
      <RadioGroupField legend="How was it?" name="rating" options={ratingChoices} defaultValue={state.values?.rating} errors={state.fieldErrors?.rating} required />
      <TextAreaField
        label="Tell others about it (optional)"
        name="text"
        rows={4}
        maxLength={2000}
        hint="Shown on the provider's page with your first name and the initial of your last name. A review cannot be changed later."
        defaultValue={state.values?.text ?? ""}
        errors={state.fieldErrors?.text}
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Publishing…" : "Publish review"}
      </Button>
    </form>
  );
}

/** Hide a published review or restore a hidden one. The reason is recorded. */
export function ModerateReviewForm({ reviewId, hidden, subject }: { reviewId: string; hidden: boolean; subject: string }) {
  const [state, action, pending] = useActionState(moderateReview, emptyActionState);
  const verb = hidden ? "Restore" : "Hide";
  return (
    <form action={action} aria-busy={pending} className="grid gap-2" noValidate>
      <input type="hidden" name="reviewId" value={reviewId} />
      <input type="hidden" name="decision" value={hidden ? "restore" : "hide"} />
      <FormMessages state={state} />
      <TextField
        label={`Reason to ${verb.toLowerCase()} (${subject})`}
        name="reason"
        required
        maxLength={500}
        defaultValue={state.values?.reason ?? ""}
        errors={state.fieldErrors?.reason}
      />
      <Button type="submit" variant="secondary" disabled={pending} aria-label={`${verb} review ${subject}`} className="justify-self-start">
        {pending ? "Saving…" : `${verb} review`}
      </Button>
    </form>
  );
}

export function DealForm({
  providerId,
  timeZone,
  services,
  minDate,
}: {
  providerId: string;
  timeZone: string;
  services: { value: string; label: string }[];
  minDate: string;
}) {
  const [state, action, pending] = useActionState(createDeal, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <input type="hidden" name="timeZone" value={timeZone} />
      <FormMessages state={state} />
      <SelectField
        label="Service"
        name="serviceId"
        required
        placeholder="Choose a service"
        options={services}
        defaultValue={state.values?.serviceId ?? ""}
        errors={state.fieldErrors?.serviceId}
      />
      <TextField
        label="Name of the deal"
        name="title"
        required
        maxLength={80}
        hint="Customers see this next to the price, for example “Winter special”."
        defaultValue={state.values?.title ?? ""}
        errors={state.fieldErrors?.title}
      />
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField
          label="Percent off"
          name="percentOff"
          inputMode="numeric"
          required
          hint="Between 5 and 70."
          defaultValue={state.values?.percentOff ?? ""}
          errors={state.fieldErrors?.percentOff}
        />
        <TextField
          label="Last day"
          name="endsOn"
          type="date"
          min={minDate}
          required
          hint="The deal starts now and runs through this day, for at most 90 days."
          defaultValue={state.values?.endsOn ?? ""}
          errors={state.fieldErrors?.endsAtUtc}
        />
      </div>
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Starting…" : "Start deal"}
      </Button>
    </form>
  );
}

export function EndDealButton({ providerId, dealId, subject }: { providerId: string; dealId: string; subject: string }) {
  const [state, action, pending] = useActionState(endDeal, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-2">
      <input type="hidden" name="providerId" value={providerId} />
      <input type="hidden" name="dealId" value={dealId} />
      <FormMessages state={state} />
      <Button type="submit" variant="secondary" disabled={pending} aria-label={`End deal ${subject}`} className="justify-self-start">
        {pending ? "Ending…" : "End deal"}
      </Button>
    </form>
  );
}
