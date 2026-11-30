import Link from "next/link";
import { isPlatformStaff } from "@/business-objects/user";
import { Button, buttonClass } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { signOut } from "@/managers/auth-actions";
import { getCurrentUser } from "@/managers/auth-manager";

/** Session-dependent part of the header. Render inside <Suspense>. */
export async function AccountMenu() {
  const user = await getCurrentUser();
  if (!user) {
    return (
      <Link href="/sign-in" className={buttonClass("secondary")}>
        Sign in
      </Link>
    );
  }
  return (
    <div className="flex items-center gap-1">
      {isPlatformStaff(user) ? (
        <Link href="/admin" className={buttonClass("ghost", "max-md:hidden")}>
          Admin
        </Link>
      ) : null}
      {/* On small screens the account lives in the bottom navigation, keeping the header from overflowing.
          "max-md:hidden" rather than "hidden md:inline-flex": the button style already sets inline-flex,
          which overrides a plain "hidden". */}
      <Link href="/account" className={buttonClass("ghost", "max-w-56 max-md:hidden")}>
        <span className="truncate">{user.displayName}</span>
      </Link>
      <form action={signOut}>
        <Button type="submit" variant="secondary">
          Sign out
        </Button>
      </form>
    </div>
  );
}

export function AccountMenuFallback() {
  return <Skeleton className="h-11 w-24" />;
}
