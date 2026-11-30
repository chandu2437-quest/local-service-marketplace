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
        <Link href="/admin" className={buttonClass("ghost", "hidden md:inline-flex")}>
          Admin
        </Link>
      ) : null}
      <Link href="/account" className={buttonClass("ghost", "max-w-40 md:max-w-56")}>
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
