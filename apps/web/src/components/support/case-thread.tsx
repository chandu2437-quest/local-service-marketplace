import { caseKindLabel, caseOutcomeLabel, formatDateTime, type SupportCase } from "@/business-objects/operations";

/** What was reported and everything written since, oldest first. Internal notes are marked. */
export function CaseThread({ supportCase, forStaff = false }: { supportCase: SupportCase; forStaff?: boolean }) {
  return (
    <ol className="grid gap-3">
      <li className="rounded-lg border border-border px-4 py-3">
        <p className="text-sm text-muted">
          {forStaff ? supportCase.openedByName : "You"} reported on {formatDateTime(supportCase.createdAtUtc)}: {caseKindLabel(supportCase.kind)}
        </p>
        <p className="mt-1 whitespace-pre-wrap">{supportCase.description}</p>
      </li>
      {supportCase.messages.map((message) => (
        <li
          key={message.id}
          className={`rounded-lg border px-4 py-3 ${message.internal ? "border-attention/30 bg-attention-surface" : message.from === "Staff" ? "border-border bg-surface" : "border-border"}`}
        >
          <p className="text-sm text-muted">
            {message.internal ? "Internal note by " : ""}
            {message.authorName} on {formatDateTime(message.createdAtUtc)}
          </p>
          <p className="mt-1 whitespace-pre-wrap">{message.body}</p>
        </li>
      ))}
      {supportCase.status === "Resolved" && supportCase.resolution ? (
        <li className="rounded-lg border border-positive/30 bg-positive-surface px-4 py-3">
          <p className="text-sm text-muted">
            Resolved on {formatDateTime(supportCase.resolvedAtUtc)}
            {supportCase.outcome ? `: ${caseOutcomeLabel(supportCase.outcome)}` : ""}
          </p>
          <p className="mt-1 whitespace-pre-wrap">{supportCase.resolution}</p>
        </li>
      ) : null}
    </ol>
  );
}
