import "server-only";
import schema from "../../config/env.schema.json";

/**
 * The only place that reads process.env. Everything else imports `env()`.
 * Variables are declared in config/env.schema.json; non-secret values live in
 * config/environments/{APP_ENV}.env and are loaded by next.config.ts.
 */
export type Env = {
  appEnv: "development" | "staging" | "production";
  siteUrl: string;
  apiBaseUrl: string;
  sessionCookieName: string;
  sessionSecret: string;
  /** Customer requests and provider offers. The API has the same flag; they must agree. */
  customerRequests: boolean;
  localDeals: boolean;
};

type Rule = { type: string; minLength?: number };

function read(name: keyof typeof schema.variables, problems: string[]): string {
  const rule: Rule = schema.variables[name];
  const value = process.env[name];
  if (!value) {
    problems.push(`${name} is missing.`);
    return "";
  }
  if (rule.type === "url" && !URL.canParse(value)) problems.push(`${name} must be an absolute URL.`);
  if (rule.type === "boolean" && value !== "true" && value !== "false") problems.push(`${name} must be true or false.`);
  if (rule.minLength && value.length < rule.minLength)
    problems.push(`${name} must be at least ${rule.minLength} characters.`);
  return value;
}

/**
 * Feature switches alone. They are ordinary committed settings, so (unlike `env()`) this
 * also works while pages are prerendered at build time, when deploy-supplied secrets are absent.
 */
export function featureFlags(): { customerRequests: boolean; localDeals: boolean } {
  const problems: string[] = [];
  const customerRequests = read("FEATURE_CUSTOMER_REQUESTS", problems) === "true";
  const localDeals = read("FEATURE_LOCAL_DEALS", problems) === "true";
  if (problems.length > 0) throw new Error(`Invalid environment configuration:\n- ${problems.join("\n- ")}`);
  return { customerRequests, localDeals };
}

let cached: Env | undefined;

/** Validated configuration. Throws one error listing every missing or invalid variable. */
export function env(): Env {
  if (cached) return cached;
  const problems: string[] = [];
  const appEnv = process.env.APP_ENV ?? "";
  if (!schema.environments.includes(appEnv))
    problems.push(`APP_ENV must be one of: ${schema.environments.join(", ")}.`);

  const value: Env = {
    appEnv: appEnv as Env["appEnv"],
    siteUrl: read("SITE_URL", problems),
    apiBaseUrl: read("API_BASE_URL", problems),
    sessionCookieName: read("SESSION_COOKIE_NAME", problems),
    sessionSecret: read("SESSION_SECRET", problems),
    customerRequests: read("FEATURE_CUSTOMER_REQUESTS", problems) === "true",
    localDeals: read("FEATURE_LOCAL_DEALS", problems) === "true",
  };
  if (problems.length > 0)
    throw new Error(`Invalid environment configuration:\n- ${problems.join("\n- ")}`);
  return (cached = value);
}
