"use client";

import { useActionState } from "react";
import { emptyActionState, type ActionState } from "@/business-objects/form-state";
import { Button } from "@/components/ui/button";
import { ErrorSummary, FormError, RadioGroupField, SelectField, TextAreaField, TextField } from "@/components/ui/form";
import { changeSlug, createBusiness, saveServiceArea, saveVerification, submitForReview, updateProfile } from "@/managers/provider-actions";

type Option = { value: string; label: string };

/** Top-of-form messages shared by every form here, with a reload link after a conflicting save. */
export function FormMessages({ state }: { state: ActionState }) {
  return (
    <>
      <FormError message={state.error} />
      <ErrorSummary messages={state.summary} />
      {state.stale ? (
        // A full page load, so the latest saved version is shown.
        <Button type="button" variant="secondary" className="justify-self-start" onClick={() => window.location.reload()}>
          Reload this page
        </Button>
      ) : null}
    </>
  );
}

export function NewBusinessForm({
  types,
  timeZones,
  defaultTimeZone,
}: {
  types: (Option & { description: string })[];
  timeZones: Option[];
  defaultTimeZone: string;
}) {
  const [state, action, pending] = useActionState(createBusiness, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid max-w-xl gap-5" noValidate>
      <FormMessages state={state} />
      <RadioGroupField
        legend="What kind of business is it?"
        name="typeKey"
        options={types}
        defaultValue={state.values?.typeKey}
        errors={state.fieldErrors?.typeKey}
        required
      />
      <TextField
        label="Business name"
        name="displayName"
        autoComplete="organization"
        required
        hint="The name customers will see."
        defaultValue={state.values?.displayName}
        errors={state.fieldErrors?.displayName}
      />
      <SelectField
        label="Time zone"
        name="timeZoneId"
        options={timeZones}
        defaultValue={state.values?.timeZoneId ?? defaultTimeZone}
        errors={state.fieldErrors?.timeZoneId}
        hint="Used for your opening hours and bookings."
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Creating…" : "Create business"}
      </Button>
    </form>
  );
}

export function ProfileForm({
  providerId,
  rowVersion,
  initial,
  timeZones,
}: {
  providerId: string;
  rowVersion: string;
  initial: { displayName: string; about: string; timeZoneId: string };
  timeZones: Option[];
}) {
  const [state, action, pending] = useActionState(updateProfile, emptyActionState);
  const values = state.values ?? initial;
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <input type="hidden" name="rowVersion" value={rowVersion} />
      <FormMessages state={state} />
      <TextField label="Business name" name="displayName" required defaultValue={values.displayName} errors={state.fieldErrors?.displayName} />
      <TextAreaField
        label="About your business"
        name="about"
        rows={5}
        hint="A few sentences customers will read on your storefront: what you do, where, and what makes you a good choice."
        defaultValue={values.about}
        errors={state.fieldErrors?.about}
      />
      <SelectField label="Time zone" name="timeZoneId" options={timeZones} defaultValue={values.timeZoneId} errors={state.fieldErrors?.timeZoneId} />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Save profile"}
      </Button>
    </form>
  );
}

export function SlugForm({ providerId, slug }: { providerId: string; slug: string }) {
  const [state, action, pending] = useActionState(changeSlug, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <FormMessages state={state} />
      <TextField
        label="Storefront address"
        name="slug"
        required
        autoCapitalize="none"
        spellCheck={false}
        hint="Lowercase letters, numbers and hyphens. Your storefront is at /provider/ followed by this. Links to your old address keep working."
        defaultValue={state.values?.slug ?? slug}
        errors={state.fieldErrors?.slug}
      />
      <Button type="submit" variant="secondary" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Change address"}
      </Button>
    </form>
  );
}

export function ServiceAreaForm({ providerId, initial }: { providerId: string; initial: { postalCode: string; serviceRadiusKm: string } }) {
  const [state, action, pending] = useActionState(saveServiceArea, emptyActionState);
  const values = state.values ?? initial;
  return (
    <form action={action} aria-busy={pending} className="grid max-w-md gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <FormMessages state={state} />
      <TextField
        label="ZIP code"
        name="postalCode"
        inputMode="numeric"
        autoComplete="postal-code"
        required
        hint="The ZIP code you work from."
        defaultValue={values.postalCode}
        errors={state.fieldErrors?.postalCode}
      />
      <TextField
        label="How far you travel (km)"
        name="serviceRadiusKm"
        inputMode="numeric"
        required
        hint="Distance from your ZIP code, in whole kilometres."
        defaultValue={values.serviceRadiusKm}
        errors={state.fieldErrors?.serviceRadiusKm}
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Save service area"}
      </Button>
    </form>
  );
}

export function VerificationForm({
  providerId,
  initial,
}: {
  providerId: string;
  initial: { legalName: string; licenseNumber: string; insuranceReference: string };
}) {
  const [state, action, pending] = useActionState(saveVerification, emptyActionState);
  const values = state.values ?? initial;
  return (
    <form action={action} aria-busy={pending} className="grid max-w-md gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <FormMessages state={state} />
      <TextField
        label="Legal name"
        name="legalName"
        required
        hint="Your registered business name, or your full name if you work alone."
        defaultValue={values.legalName}
        errors={state.fieldErrors?.legalName}
      />
      <TextField
        label="Licence number (optional)"
        name="licenseNumber"
        hint="If your trade needs a licence."
        defaultValue={values.licenseNumber}
        errors={state.fieldErrors?.licenseNumber}
      />
      <TextField
        label="Insurance reference (optional)"
        name="insuranceReference"
        hint="Your liability insurance policy number."
        defaultValue={values.insuranceReference}
        errors={state.fieldErrors?.insuranceReference}
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Save verification details"}
      </Button>
    </form>
  );
}

export function SubmitForReviewForm({ providerId, canSubmit }: { providerId: string; canSubmit: boolean }) {
  const [state, action, pending] = useActionState(submitForReview, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-3">
      <input type="hidden" name="providerId" value={providerId} />
      <FormMessages state={state} />
      <Button type="submit" disabled={!canSubmit || pending} className="justify-self-start">
        {pending ? "Submitting…" : "Submit for review"}
      </Button>
      {canSubmit ? null : <p className="text-sm text-muted">Finish every step above to submit your business for review.</p>}
    </form>
  );
}
