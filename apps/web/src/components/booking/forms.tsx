"use client";

import { useActionState, type ReactNode } from "react";
import { hoursInput, minutesToTime, weekDays, type ProviderCalendar } from "@/business-objects/booking";
import { emptyActionState, type ActionState } from "@/business-objects/form-state";
import { Button } from "@/components/ui/button";
import { CheckboxField, ErrorSummary, FormError, TextAreaField, TextField } from "@/components/ui/form";
import { addTimeOff, cancelBooking, moveBooking, paySandbox, removeTimeOff, saveHours, setUpPayouts, startCheckout } from "@/managers/booking-actions";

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

export type SlotChoice = { startUtc: string; label: string };
export type SlotDayChoice = { date: string; label: string; slots: SlotChoice[] };

/** Checkout step: choose a time and say where the job is. Submitting reserves the time and asks for payment. */
export function CheckoutForm({
  quoteId,
  idempotencyKey,
  days,
  place,
  timeZoneName,
}: {
  quoteId: string;
  idempotencyKey: string;
  days: SlotDayChoice[];
  place: { city: string; region: string; postalCode: string };
  timeZoneName: string;
}) {
  const [state, action, pending] = useActionState(startCheckout, emptyActionState);
  const values = state.values ?? {};
  const errors = state.fieldErrors ?? {};
  return (
    <form action={action} aria-busy={pending} className="grid gap-6" noValidate>
      <input type="hidden" name="quoteId" value={quoteId} />
      <input type="hidden" name="idempotencyKey" value={idempotencyKey} />
      <Messages state={state} />

      <fieldset aria-describedby={errors.startUtc ? "slot-error" : "slot-hint"}>
        <legend className="text-lg font-semibold">Choose a time</legend>
        <p id="slot-hint" className="mt-1 text-sm text-muted">
          Times are shown in {timeZoneName}, the provider&apos;s local time.
        </p>
        {errors.startUtc ? (
          <p id="slot-error" role="alert" className="mt-2 text-sm text-critical">
            {errors.startUtc.join(" ")}
          </p>
        ) : null}
        <div className="mt-3 grid gap-4">
          {days.map((day) => (
            <div key={day.date}>
              <h3 className="text-sm font-semibold">{day.label}</h3>
              {day.slots.length === 0 ? (
                <p className="mt-1 text-sm text-muted">No times available.</p>
              ) : (
                <div className="mt-2 flex flex-wrap gap-2">
                  {day.slots.map((slot) => (
                    <label
                      key={slot.startUtc}
                      className="flex min-h-11 cursor-pointer items-center gap-2 rounded-lg border border-border bg-background px-3 text-sm font-medium has-checked:border-primary has-checked:bg-surface has-focus-visible:outline-2 has-focus-visible:outline-primary"
                    >
                      <input
                        type="radio"
                        name="startUtc"
                        value={slot.startUtc}
                        defaultChecked={values.startUtc === slot.startUtc}
                        aria-label={`${day.label} at ${slot.label}`}
                        className="size-4 accent-primary"
                      />
                      <span aria-hidden="true">{slot.label}</span>
                    </label>
                  ))}
                </div>
              )}
            </div>
          ))}
        </div>
      </fieldset>

      <fieldset className="grid gap-4">
        <legend className="text-lg font-semibold">Where is the job?</legend>
        <p className="text-sm text-muted">
          Your address is kept private. The provider sees it only once your booking is paid and confirmed.
        </p>
        <TextField label="Street address" name="line1" autoComplete="address-line1" defaultValue={values.line1 ?? ""} errors={errors.line1} required />
        <TextField label="Apartment, suite or unit (optional)" name="line2" autoComplete="address-line2" defaultValue={values.line2 ?? ""} errors={errors.line2} />
        <div className="grid gap-4 sm:grid-cols-3">
          <TextField label="City" name="city" autoComplete="address-level2" defaultValue={values.city ?? place.city} errors={errors.city} required />
          <TextField label="State" name="region" autoComplete="address-level1" defaultValue={values.region ?? place.region} errors={errors.region} required />
          <TextField
            label="ZIP code"
            name="postalCode"
            autoComplete="postal-code"
            inputMode="numeric"
            defaultValue={values.postalCode ?? place.postalCode}
            errors={errors.postalCode}
            hint={`This price is for ${place.postalCode}.`}
            required
          />
        </div>
        <TextAreaField
          label="Access instructions (optional)"
          name="accessInstructions"
          rows={3}
          hint="Gate codes, parking, pets. Shown to the provider with the address."
          defaultValue={values.accessInstructions ?? ""}
          errors={errors.accessInstructions}
        />
      </fieldset>

      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Reserving your time…" : "Continue to payment"}
      </Button>
    </form>
  );
}

/** The sandbox stand-in for a payment processor's page: no card details, no real money. */
export function SandboxPayForms({ bookingId }: { bookingId: string }) {
  return (
    <div className="flex flex-wrap gap-3">
      <ActionButton action={paySandbox} hidden={{ bookingId, outcome: "succeeded" }} label="Pay now" pendingLabel="Paying…" variant="primary" />
      <ActionButton action={paySandbox} hidden={{ bookingId, outcome: "failed" }} label="Simulate a declined card" pendingLabel="Declining…" />
    </div>
  );
}

export function CancelBookingForm({
  bookingId,
  returnTo,
  reasonRequired,
  note,
  subject,
}: {
  bookingId: string;
  returnTo: string;
  reasonRequired: boolean;
  note: ReactNode;
  /** Who or what the booking is for, to tell several cancel buttons on a page apart. */
  subject?: string;
}) {
  const [state, action, pending] = useActionState(cancelBooking, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-3" noValidate>
      <input type="hidden" name="bookingId" value={bookingId} />
      <input type="hidden" name="returnTo" value={returnTo} />
      <Messages state={state} />
      <TextField
        label={reasonRequired ? "Reason for cancelling" : "Reason for cancelling (optional)"}
        name="reason"
        defaultValue={state.values?.reason ?? ""}
        errors={state.fieldErrors?.reason}
        required={reasonRequired}
      />
      <p className="text-sm text-muted">{note}</p>
      <Button type="submit" variant="secondary" disabled={pending} aria-label={subject ? `Cancel booking ${subject}` : undefined} className="justify-self-start">
        {pending ? "Cancelling…" : "Cancel booking"}
      </Button>
    </form>
  );
}

export function MoveBookingButton({ bookingId, providerId, step, subject }: { bookingId: string; providerId: string; step: "start" | "complete"; subject: string }) {
  return (
    <ActionButton
      action={moveBooking}
      hidden={{ bookingId, providerId, step }}
      label={step === "start" ? "Start job" : "Mark as completed"}
      pendingLabel="Saving…"
      variant="primary"
      ariaLabel={`${step === "start" ? "Start job" : "Mark as completed"} ${subject}`}
    />
  );
}

export function SetUpPayoutsButton({ providerId, resume = false }: { providerId: string; resume?: boolean }) {
  return (
    <ActionButton action={setUpPayouts} hidden={{ providerId }} label={resume ? "Continue payout setup" : "Set up payouts"} pendingLabel="Setting up…" variant="primary" />
  );
}

export function RemoveTimeOffButton({ providerId, timeOffId, subject }: { providerId: string; timeOffId: string; subject: string }) {
  return <ActionButton action={removeTimeOff} hidden={{ providerId, timeOffId }} label="Remove" pendingLabel="Removing…" ariaLabel={`Remove time off ${subject}`} />;
}

/** Working hours: one time range per ticked day, in the business's local time. */
export function HoursForm({ providerId, calendar }: { providerId: string; calendar: ProviderCalendar }) {
  const [state, action, pending] = useActionState(saveHours, emptyActionState);
  const errors = state.fieldErrors ?? {};
  const saved = Object.fromEntries(calendar.windows.map((window) => [window.day, window]));
  const value = (name: string, fallback: string) => state.values?.[name] ?? fallback;
  const timeClass = "block min-h-11 w-full rounded-lg border border-border bg-background px-3 text-base";
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <Messages state={state} />
      <div className="grid gap-3">
        {weekDays.map((day) => {
          const window = saved[day];
          const open = state.values ? Boolean(state.values[hoursInput.open(day)]) : Boolean(window);
          const dayErrors = [...(errors[hoursInput.start(day)] ?? []), ...(errors[hoursInput.end(day)] ?? [])];
          return (
            <fieldset key={day} className="grid gap-2 rounded-lg border border-border px-3 py-2 sm:grid-cols-[10rem_1fr_1fr] sm:items-center">
              <legend className="sr-only">{day}</legend>
              <CheckboxField label={day} name={hoursInput.open(day)} defaultChecked={open} />
              <label className="grid gap-1 text-sm">
                <span className="text-muted">Opens</span>
                <input type="time" name={hoursInput.start(day)} aria-label={`${day} opens`} defaultValue={value(hoursInput.start(day), window ? minutesToTime(window.startMinute) : "08:00")} className={timeClass} />
              </label>
              <label className="grid gap-1 text-sm">
                <span className="text-muted">Closes</span>
                <input type="time" name={hoursInput.end(day)} aria-label={`${day} closes`} defaultValue={value(hoursInput.end(day), window ? minutesToTime(window.endMinute) : "18:00")} className={timeClass} />
              </label>
              {dayErrors.length > 0 ? <p className="text-sm text-critical sm:col-span-3">{dayErrors.join(" ")}</p> : null}
            </fieldset>
          );
        })}
      </div>
      <TextField
        label="Gap between jobs (minutes)"
        name={hoursInput.buffer}
        inputMode="numeric"
        hint="Travel time kept free before and after every job."
        defaultValue={value(hoursInput.buffer, String(calendar.travelBufferMinutes))}
        errors={errors[hoursInput.buffer]}
        className="max-w-xs"
      />
      <Button type="submit" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Save working hours"}
      </Button>
    </form>
  );
}

export function TimeOffForm({ providerId, timeZone }: { providerId: string; timeZone: string }) {
  const [state, action, pending] = useActionState(addTimeOff, emptyActionState);
  const values = state.values ?? {};
  const errors = state.fieldErrors ?? {};
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <input type="hidden" name="timeZone" value={timeZone} />
      <Messages state={state} />
      <div className="grid gap-4 sm:grid-cols-3">
        <TextField label="Date" name="date" type="date" defaultValue={values.date ?? ""} errors={errors.date} required />
        <TextField label="From" name="from" type="time" defaultValue={values.from ?? "09:00"} required />
        <TextField label="Until" name="until" type="time" defaultValue={values.until ?? "17:00"} errors={errors.until} required />
      </div>
      <TextField label="Note (optional)" name="reason" defaultValue={values.reason ?? ""} errors={errors.reason} hint="Only your team sees this." />
      <Button type="submit" variant="secondary" disabled={pending} className="justify-self-start">
        {pending ? "Saving…" : "Block this time"}
      </Button>
    </form>
  );
}
