"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import type { ActionState } from "@/business-objects/form-state";
import type { ModerationIntent } from "@/business-objects/provider";
import { marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { failure, formValues, text } from "@/managers/action-support";
import { requireAccessToken } from "@/managers/auth-manager";

const notices: Record<ModerationIntent, string> = {
  approve: "approved",
  reject: "rejected",
  suspend: "suspended",
  reinstate: "reinstated",
};

/** Approves, rejects, suspends or reinstates a provider. The API checks the role and records the reason. */
export async function moderateProvider(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const intent = text(formData, "intent") as ModerationIntent;
  const reason = text(formData, "reason");
  const page = `/admin/providers/${providerId}`;
  const token = await requireAccessToken(page);
  const api = marketplaceApi(token);
  const params = { path: { providerId } };
  if (!(intent in notices)) return { error: "Choose an action.", values };
  try {
    if (intent === "approve" || intent === "reject")
      await unwrap(
        api.POST("/v1/admin/providers/{providerId}/review", { params, body: { decision: intent === "approve" ? "Approve" : "Reject", reason } }),
      );
    else if (intent === "suspend") await unwrap(api.POST("/v1/admin/providers/{providerId}/suspend", { params, body: { reason } }));
    else await unwrap(api.POST("/v1/admin/providers/{providerId}/reinstate", { params, body: { reason } }));
  } catch (error) {
    return failure(error, values, ["reason"]);
  }
  revalidatePath("/", "layout");
  redirect(`${page}?notice=${notices[intent]}`);
}
