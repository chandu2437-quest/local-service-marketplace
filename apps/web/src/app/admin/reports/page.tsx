import type { Metadata } from "next";
import { Suspense } from "react";
import { formatMonth } from "@/business-objects/growth";
import { formatMoney } from "@/business-objects/money";
import { isPlatformStaff } from "@/business-objects/user";
import { AdminNav, AdminTable, NoAdminAccess } from "@/components/admin/shared";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { requireUser } from "@/managers/auth-manager";
import { getRevenueReport } from "@/managers/growth-manager";

export const metadata: Metadata = { title: "Reports (admin)" };

export default function AdminReportsPage() {
  return (
    <Page icon="bolt" tone="violet" title="Reports" intro="Money and jobs by month, worked out from the bookings and the payment ledger each time this page is opened.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading the report">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Reports />
      </Suspense>
    </Page>
  );
}

async function Reports() {
  const user = await requireUser("/admin/reports");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const report = await getRevenueReport("/admin/reports", 12);
  const money = (amount: number | string) => formatMoney(amount, report.currency);

  return (
    <div className="flex flex-col gap-6">
      <AdminNav current="/admin/reports" />
      <p className="text-base">
        <span className="text-2xl font-semibold">{report.completedJobsEver}</span> jobs completed since the start.
      </p>
      <AdminTable
        label="Revenue table"
        caption="Money and jobs by calendar month"
        minWidth="56rem"
        head={["Month", "Charged", "Refunded", "Jobs completed", "Commission", "Providers' share", "Cancelled"]}
      >
        {report.months.map((month) => (
          <tr key={month.month} className="border-t border-border">
            <th scope="row" className="px-4 py-3 font-medium">
              {formatMonth(month.month)}
            </th>
            <td className="px-4 py-3">{money(month.charged)}</td>
            <td className="px-4 py-3">{money(month.refunded)}</td>
            <td className="px-4 py-3">{month.completedJobs}</td>
            <td className="px-4 py-3">{money(month.commission)}</td>
            <td className="px-4 py-3">{money(month.providerShare)}</td>
            <td className="px-4 py-3">{month.cancelledBookings}</td>
          </tr>
        ))}
      </AdminTable>
      <ul className="max-w-2xl list-disc pl-5 text-sm text-muted">
        <li>Months are calendar months in UTC.</li>
        <li>Charged and refunded come from the payment ledger, by the day the money moved.</li>
        <li>Commission and the providers&apos; share are for jobs completed in that month: what the customer paid and kept, split by the commission rate frozen on each booking.</li>
        <li>The providers&apos; share is what they earned, not what has been paid out: paying providers is not automated yet.</li>
      </ul>
    </div>
  );
}
