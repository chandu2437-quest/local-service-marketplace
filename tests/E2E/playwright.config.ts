import { defineConfig, devices } from "@playwright/test";

const root = "../..";

/**
 * End-to-end tests against the real stack. Needs SQL Server running
 * (docker compose -f infra/docker-compose.yml up -d). The API and web app are started
 * here unless they are already running.
 */
export default defineConfig({
  testDir: "./specs",
  fullyParallel: true,
  // The dev server compiles on demand and password hashing is deliberately slow.
  workers: 4,
  expect: { timeout: 15_000 },
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["github"], ["html", { open: "never" }]] : "list",
  use: { baseURL: "http://localhost:3100", trace: "retain-on-failure" },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", use: { ...devices["Pixel 7"] } },
  ],
  webServer: [
    {
      command: "bash -c 'source scripts/dev-env.sh && dotnet run --project src/Marketplace.Api'",
      cwd: root,
      url: "http://localhost:5180/health/ready",
      reuseExistingServer: true,
      timeout: 180_000,
    },
    {
      command: "npm run dev",
      cwd: `${root}/apps/web`,
      url: "http://localhost:3100",
      reuseExistingServer: true,
      timeout: 120_000,
    },
  ],
});
