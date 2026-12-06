// Fails the build when any environment is missing a setting, has an invalid value,
// defines an unknown key, or commits a value that must be supplied at deploy time.
// Runs before `dev`, `build` and `lint` (see package.json).
import { readFileSync, existsSync } from "node:fs";
import { parseEnv } from "node:util";
import { fileURLToPath } from "node:url";
import path from "node:path";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const schema = JSON.parse(readFileSync(path.join(root, "config/env.schema.json"), "utf8"));

export function validateValue(name, rule, value) {
  if (value === undefined || value === "") return `${name} is missing.`;
  if (rule.type === "url") {
    try {
      new URL(value);
    } catch {
      return `${name} must be an absolute URL.`;
    }
  }
  if (rule.type === "boolean" && value !== "true" && value !== "false") return `${name} must be true or false.`;
  if (rule.minLength && value.length < rule.minLength)
    return `${name} must be at least ${rule.minLength} characters.`;
  return null;
}

const issues = [];
for (const environment of schema.environments) {
  const relative = `config/environments/${environment}.env`;
  const file = path.join(root, relative);
  if (!existsSync(file)) {
    issues.push(`${relative}: required environment file does not exist.`);
    continue;
  }
  const values = parseEnv(readFileSync(file, "utf8"));

  for (const [name, rule] of Object.entries(schema.variables)) {
    if (rule.suppliedAtDeploy) {
      if (name in values && environment !== "development")
        issues.push(`${relative}: ${name} must not be committed. Supply it from the deployment's secret store.`);
      continue; // presence is enforced when the server starts
    }
    const problem = validateValue(name, rule, values[name]);
    if (problem) issues.push(`${relative}: ${problem}`);
  }
  for (const name of Object.keys(values))
    if (!(name in schema.variables))
      issues.push(`${relative}: ${name} is not declared in config/env.schema.json.`);
}

if (issues.length > 0) {
  console.error("Environment configuration is incomplete:\n" + issues.map((i) => `  error  ${i}`).join("\n"));
  process.exit(1);
}
console.log(
  `Environment verified: ${Object.keys(schema.variables).length} variables x ${schema.environments.length} environments (${schema.environments.join(", ")}).`,
);
