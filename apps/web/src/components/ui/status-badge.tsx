type Tone = "neutral" | "positive" | "attention" | "critical";

const tones: Record<Tone, string> = {
  neutral: "bg-surface text-muted border-border",
  positive: "bg-positive-surface text-positive border-positive/30",
  attention: "bg-attention-surface text-attention border-attention/30",
  critical: "bg-critical-surface text-critical border-critical/30",
};

const statusTones: Record<string, Tone> = {
  Active: "positive",
  Approved: "positive",
  PendingReview: "attention",
  Pending: "attention",
  Published: "positive",
  Draft: "neutral",
  Archived: "neutral",
  NotSubmitted: "neutral",
  ComingSoon: "neutral",
  Suspended: "critical",
  Rejected: "critical",
};

const statusLabels: Record<string, string> = {
  PendingReview: "Pending review",
  NotSubmitted: "Not submitted",
  ComingSoon: "Coming soon",
};

/** One consistent way to show any status. Meaning is carried by the text, not only the colour. */
export function StatusBadge({ status, tone }: { status: string; tone?: Tone }) {
  return (
    <span
      className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-medium ${tones[tone ?? statusTones[status] ?? "neutral"]}`}
    >
      {statusLabels[status] ?? status}
    </span>
  );
}
