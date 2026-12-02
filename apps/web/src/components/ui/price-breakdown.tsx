import type { ReactNode } from "react";
import { Price } from "@/components/ui/price";

type Line = { code: string; label: string; amount: number | string };

/** The one way to show how a price is made up: a line per part and the total, as the API computed them. */
export function PriceBreakdownTable({
  caption,
  lines,
  total,
  currency,
  totalLabel = "Total",
  children,
}: {
  caption: string;
  lines: Line[];
  total: number | string;
  currency: string;
  totalLabel?: string;
  /** Notes shown under the table, inside the same frame. */
  children?: ReactNode;
}) {
  return (
    <div className="rounded-xl border border-border bg-background">
      <table className="w-full text-left text-sm">
        <caption className="border-b border-border px-4 py-3 text-left text-base font-semibold">{caption}</caption>
        <tbody>
          {lines.map((line) => (
            <tr key={line.code} className="border-b border-border">
              <th scope="row" className="px-4 py-2 font-normal">
                {line.label}
              </th>
              <td className="px-4 py-2 text-right">
                <Price amount={line.amount} currency={currency} />
              </td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row" className="px-4 py-3 font-semibold">
              {totalLabel}
            </th>
            <td className="px-4 py-3 text-right text-base font-semibold">
              <Price amount={total} currency={currency} />
            </td>
          </tr>
        </tfoot>
      </table>
      {children}
    </div>
  );
}
