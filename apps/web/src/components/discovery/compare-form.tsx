"use client";

import Form from "next/form";
import { useState, type ChangeEvent, type ReactNode } from "react";
import { discoveryParam } from "@/business-objects/discovery";
import { Button } from "@/components/ui/button";

/**
 * Wraps the results so ticked providers can be compared side by side. Keeps the selection
 * to `max`; the comparison page (and the API) check it again, so this works without scripts too.
 */
export function CompareForm({ max, hidden, children }: { max: number; hidden: ReactNode; children: ReactNode }) {
  const [count, setCount] = useState(0);
  const [limitReached, setLimitReached] = useState(false);

  function onChange(event: ChangeEvent<HTMLFormElement>) {
    const target = event.target as unknown as HTMLInputElement;
    if (target.name !== discoveryParam.service) return;
    const ticked = event.currentTarget.querySelectorAll<HTMLInputElement>(`input[name="${discoveryParam.service}"]:checked`).length;
    if (ticked > max) {
      target.checked = false;
      setLimitReached(true);
      return;
    }
    setLimitReached(false);
    setCount(ticked);
  }

  return (
    <Form action="/compare" onChange={onChange} className="grid gap-4">
      {hidden}
      {children}
      <div className="sticky bottom-16 z-10 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-background/95 px-4 py-3 shadow-md backdrop-blur md:bottom-4">
        <p role="status" className="text-sm">
          {limitReached
            ? `You can compare up to ${max} at a time. Untick one to pick another.`
            : count === 0
              ? `Tick up to ${max} providers to compare them side by side.`
              : `${count} selected to compare.`}
        </p>
        <Button type="submit" variant="secondary">
          Compare selected
        </Button>
      </div>
    </Form>
  );
}
