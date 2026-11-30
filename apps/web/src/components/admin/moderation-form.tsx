"use client";

import { useActionState } from "react";
import { emptyActionState } from "@/business-objects/form-state";
import type { ModerationIntent } from "@/business-objects/provider";
import { FormMessages } from "@/components/business/forms";
import { Button } from "@/components/ui/button";
import { TextAreaField } from "@/components/ui/form";
import { moderateProvider } from "@/managers/admin-actions";

const labels: Record<ModerationIntent, string> = {
  approve: "Approve",
  reject: "Reject",
  suspend: "Suspend",
  reinstate: "Reinstate",
};

/** Moderation actions for a provider. Every action needs a reason, which is recorded. */
export function ModerationForm({ providerId, intents }: { providerId: string; intents: ModerationIntent[] }) {
  const [state, action, pending] = useActionState(moderateProvider, emptyActionState);
  return (
    <form action={action} aria-busy={pending} className="grid gap-4" noValidate>
      <input type="hidden" name="providerId" value={providerId} />
      <FormMessages state={state} />
      <TextAreaField
        label="Reason"
        name="reason"
        rows={3}
        required
        hint="Required. It is recorded, and the provider sees it if you reject their business."
        defaultValue={state.values?.reason ?? ""}
        errors={state.fieldErrors?.reason}
      />
      <div className="flex flex-wrap gap-3">
        {intents.map((intent) => (
          <Button
            key={intent}
            type="submit"
            name="intent"
            value={intent}
            variant={intent === "approve" || intent === "reinstate" ? "primary" : "secondary"}
            disabled={pending}
          >
            {labels[intent]}
          </Button>
        ))}
      </div>
    </form>
  );
}
