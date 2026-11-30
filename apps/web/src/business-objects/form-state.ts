/** What a form's server action returns when it does not redirect. */
export type ActionState = {
  /** One message for the whole form. */
  error?: string;
  /** Messages keyed by input name. */
  fieldErrors?: Record<string, string[]>;
  /** Problems that could not be matched to an input; listed at the top of the form. */
  summary?: string[];
  /** Someone else saved first; the form offers a reload. */
  stale?: boolean;
  /** What was typed, so a failed attempt does not clear the form. */
  values?: Record<string, string>;
};

export const emptyActionState: ActionState = {};
