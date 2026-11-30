import { formatMoney } from "@/business-objects/money";

/** The one way to show an amount of money. `amount` is whole minor units (cents). */
export function Price({ amount, currency, className }: { amount: number | string; currency: string; className?: string }) {
  return <span className={`tabular-nums ${className ?? ""}`.trim()}>{formatMoney(amount, currency)}</span>;
}

/** A service's lowest possible price ("from $70.00"), or "Quote required" when it cannot be priced up front. */
export function StartingPrice({
  amount,
  currency,
  requiresQuote,
  className,
}: {
  amount: number | string | null | undefined;
  currency: string;
  requiresQuote: boolean;
  className?: string;
}) {
  if (requiresQuote || amount === null || amount === undefined) return <span className={className}>Quote required</span>;
  return (
    <span className={className}>
      from <Price amount={amount} currency={currency} />
    </span>
  );
}
