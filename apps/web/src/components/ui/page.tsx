import type { ReactNode } from "react";

/** Standard page frame: the single h1, an optional intro and consistent spacing. */
export function Page({ title, intro, children }: { title: string; intro?: ReactNode; children: ReactNode }) {
  return (
    <div className="mx-auto w-full max-w-5xl px-4 py-8 md:py-12">
      <h1 className="text-2xl font-semibold tracking-tight md:text-3xl">{title}</h1>
      {intro ? <p className="mt-2 max-w-2xl text-muted">{intro}</p> : null}
      <div className="mt-6 md:mt-8">{children}</div>
    </div>
  );
}
