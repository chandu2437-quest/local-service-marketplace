import Link from "next/link";
import { Suspense } from "react";
import { buttonClass } from "@/components/ui/button";
import { brandName } from "@/business-objects/brand";
import { Icon } from "@/components/ui/icons";
import { AccountMenu, AccountMenuFallback } from "./account-menu";

export function SiteHeader() {
  return (
    <header className="sticky top-0 z-20 border-b border-border bg-background/95 backdrop-blur">
      <div className="mx-auto flex h-16 w-full max-w-5xl items-center justify-between gap-3 px-4">
        <Link href="/" className="group flex min-h-11 items-center gap-2 rounded-lg text-base font-semibold">
          <span aria-hidden="true" className="grid size-9 place-items-center rounded-xl bg-linear-to-br from-primary to-accent-sky text-primary-foreground shadow-sm">
            <Icon name="sparkles" size={20} className="group-hover:animate-wiggle" />
          </span>
          <span>{brandName}</span>
        </Link>
        <nav aria-label="Account" className="flex items-center gap-1">
          <Link href="/business" className={buttonClass("ghost", "max-md:hidden")}>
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
