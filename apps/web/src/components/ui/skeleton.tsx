/** Placeholder block shown while content loads. Hidden from assistive technology. */
export function Skeleton({ className = "" }: { className?: string }) {
  return <div aria-hidden="true" className={`animate-pulse rounded-md bg-surface-strong ${className}`.trim()} />;
}

/** Wraps skeletons so screen readers hear one "loading" announcement instead of silence. */
export function LoadingRegion({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div role="status" aria-live="polite">
      <span className="sr-only">{label}</span>
      {children}
    </div>
  );
}

/** Stand-in for a whole page (title, intro and content) while its data loads. */
export function PageSkeleton({ label }: { label: string }) {
  return (
    <div className="mx-auto w-full max-w-5xl px-4 py-8 md:py-12">
      <LoadingRegion label={label}>
        <Skeleton className="h-8 w-56 max-w-full" />
        <Skeleton className="mt-3 h-4 w-80 max-w-full" />
        <div className="mt-8 grid gap-4">
          <Skeleton className="h-28" />
          <Skeleton className="h-28" />
        </div>
      </LoadingRegion>
    </div>
  );
}
