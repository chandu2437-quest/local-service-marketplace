import type { NextConfig } from "next";
import { existsSync } from "node:fs";
import path from "node:path";

// APP_ENV selects the committed, non-secret settings file. Values already present in the
// process environment (deployment secrets, overrides) win over the file.
const appEnv = process.env.APP_ENV;
if (!appEnv) throw new Error("APP_ENV is not set. Use development, staging or production.");
const envFile = path.join(process.cwd(), "config", "environments", `${appEnv}.env`);
if (!existsSync(envFile)) throw new Error(`No settings file for APP_ENV=${appEnv}: ${envFile}`);
process.loadEnvFile(envFile);

const nextConfig: NextConfig = {
  cacheComponents: true,
  partialPrefetching: true,
  poweredByHeader: false,
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
