import Link from "next/link";
import { Suspense } from "react";
import { buttonClass } from "@/components/ui/button";
import { AccountMenu, AccountMenuFallback } from "./account-menu";

export function SiteHeader() {
  return (
    <header className="sticky top-0 z-20 border-b border-border bg-background/95 backdrop-blur">
      <div className="mx-auto flex h-16 w-full max-w-5xl items-center justify-between gap-3 px-4">
        <Link href="/" className="flex min-h-11 items-center gap-2 rounded-lg text-base font-semibold">
          <span aria-hidden="true" className="grid size-8 place-items-center rounded-lg bg-primary text-sm text-primary-foreground">
            LS
          </span>
          <span>Local Services</span>
        </Link>
        <nav aria-label="Account" className="flex items-center gap-1">
          <Link href="/business" className={buttonClass("ghost", "hidden md:inline-flex")}>
            List your business
          </Link>
          <Suspense fallback={<AccountMenuFallback />}>
            <AccountMenu />
          </Suspense>
        </nav>
      </div>
    </header>
  );
}
