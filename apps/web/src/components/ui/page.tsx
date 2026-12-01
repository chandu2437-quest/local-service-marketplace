import type { ReactNode } from "react";
import { IconTile, type IconName, type Tone } from "@/components/ui/icons";

/** Standard page frame: the single h1, an optional icon and intro, and consistent spacing. */
export function Page({
  title,
  intro,
  icon,
  tone = "teal",
  children,
}: {
  title: string;
  intro?: ReactNode;
  icon?: IconName;
  tone?: Tone;
  children: ReactNode;
}) {
  return (
    <div className="mx-auto w-full max-w-5xl px-4 py-8 md:py-12">
      <div className="flex items-center gap-3">
        {icon ? <IconTile name={icon} tone={tone} motion="pop" /> : null}
        <h1 className="text-2xl font-semibold tracking-tight md:text-3xl">{title}</h1>
      </div>
      <div aria-hidden="true" className="mt-3 h-1 w-14 rounded-full bg-linear-to-r from-primary via-accent-sky to-accent-violet" />
      {intro ? <p className="mt-3 max-w-2xl text-muted">{intro}</p> : null}
      <div className="mt-6 md:mt-8">{children}</div>
    </div>
  );
}
