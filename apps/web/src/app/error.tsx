"use client";

import { useEffect } from "react";
import { Button } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { ErrorState } from "@/components/ui/states";

export default function ErrorPage({ error, retry }: { error: unknown; retry: () => void }) {
  useEffect(() => {
    console.error(error);
  }, [error]);

  return (
    <Page title="Something went wrong">
      <ErrorState
        title="We couldn't load this page"
        description="This is a problem on our side, not yours. Try again in a moment."
        action={<Button onClick={() => retry()}>Try again</Button>}
      />
    </Page>
  );
}
