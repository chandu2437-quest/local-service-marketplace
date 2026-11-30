import { ButtonLink } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { EmptyState } from "@/components/ui/states";

export default function NotFound() {
  return (
    <Page title="Page not found">
      <EmptyState
        title="We couldn't find that page"
        description="The link may be out of date, or the page may have moved."
        action={<ButtonLink href="/">Go to home</ButtonLink>}
      />
    </Page>
  );
}
