import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { formatDateTime } from "@/business-objects/operations";
import { isPlatformStaff } from "@/business-objects/user";
import { AdminNav, NoAdminAccess } from "@/components/admin/shared";
import { noticeText } from "@/components/business/shared";
import { ModerateReviewForm } from "@/components/growth/forms";
import { Stars } from "@/components/growth/reviews";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { requireUser } from "@/managers/auth-manager";
import { listReviewsForStaff } from "@/managers/growth-manager";

export const metadata: Metadata = { title: "Reviews (admin)" };

const notices = { hidden: "Review hidden. It no longer shows or counts on the storefront.", restored: "Review restored." };

export default function AdminReviewsPage({ searchParams }: PageProps<"/admin/reviews">) {
  return (
    <Page icon="sparkles" tone="teal" title="Reviews" intro="What customers wrote after completed jobs, newest first. A review cannot be edited; an admin can hide one, with a reason.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading reviews">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Reviews searchParams={searchParams} />
      </Suspense>
    </Page>
  );
}

async function Reviews({ searchParams }: Pick<PageProps<"/admin/reviews">, "searchParams">) {
  const user = await requireUser("/admin/reviews");
  if (!isPlatformStaff(user)) return <NoAdminAccess />;
  const reviews = await listReviewsForStaff("/admin/reviews");
  const notice = noticeText(notices, (await searchParams).notice);
  const isAdmin = user.platformRole === "Admin";

  return (
    <div className="flex flex-col gap-6">
      <AdminNav current="/admin/reviews" />
      {notice ? <Notice>{notice}</Notice> : null}
      {reviews.length === 0 ? (
        <EmptyState title="No reviews yet" description="Reviews appear here when customers write them after a completed job." />
      ) : (
        <ul className="grid max-w-3xl gap-4">
          {reviews.map((review) => (
            <li key={review.id} className="grid gap-3 rounded-xl border border-border p-4">
              <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
                <Stars rating={review.rating} />
                <span className="text-sm font-medium">{review.authorName}</span>
                <StatusBadge status={review.status ?? "Published"} tone={review.status === "Hidden" ? "critical" : "positive"} />
              </div>
              <p className="text-sm text-muted">
                About{" "}
                <Link href={`/admin/providers/${review.providerId}`} className="font-medium text-primary underline">
                  {review.providerName}
                </Link>
                , booking{" "}
                <Link href={`/admin/bookings/${review.bookingId}`} className="font-medium text-primary underline">
                  {review.bookingReference}
                </Link>
                , {formatDateTime(review.createdAtUtc)}
              </p>
              {review.text ? <p className="whitespace-pre-wrap text-sm">{review.text}</p> : <p className="text-sm text-muted">No text, only a rating.</p>}
              {review.hiddenReason ? <p className="text-sm text-critical">Hidden because: {review.hiddenReason}</p> : null}
              {isAdmin ? (
                <ModerateReviewForm reviewId={review.id} hidden={review.status === "Hidden"} subject={`by ${review.authorName} for ${review.bookingReference}`} />
              ) : null}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
