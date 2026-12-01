import { defineConfig, devices } from "@playwright/test";

const root = "../..";

// Ports can be moved (E2E_API_PORT, E2E_WEB_PORT) to test beside an app that is already
// running. E2E_WEB_PRODUCTION=1 tests a production build instead of the dev server.
const apiPort = process.env.E2E_API_PORT ?? "5180";
const webPort = process.env.E2E_WEB_PORT ?? "3100";
const apiUrl = `http://localhost:${apiPort}`;
const webUrl = `http://localhost:${webPort}`;
const webCommand = process.env.E2E_WEB_PRODUCTION
  ? `npx next build && npx next start -p ${webPort}`
  : `npx next dev -p ${webPort}`;

/**
 * End-to-end tests against the real stack. Needs SQL Server running
 * (docker compose -f infra/docker-compose.yml up -d). The API and web app are started
 * here unless they are already running.
 */
export default defineConfig({
  testDir: "./specs",
  fullyParallel: true,
  // The dev server compiles on demand and password hashing is deliberately slow.
  // CI runners are small: fewer workers and more time keep results independent of load.
  workers: process.env.CI ? 2 : 4,
  timeout: process.env.CI ? 60_000 : 30_000,
  expect: { timeout: 15_000 },
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["github"], ["html", { open: "never" }]] : "list",
  // Decorative animations are switched off in tests, as they are for people who ask for
  // reduced motion: results do not depend on animation timing.
  use: { baseURL: webUrl, trace: "retain-on-failure", reducedMotion: "reduce" },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", use: { ...devices["Pixel 7"] } },
  ],
  webServer: [
    {
      command: `bash -c 'source scripts/dev-env.sh && dotnet run --project src/Marketplace.Api --urls ${apiUrl}'`,
      cwd: root,
      url: `${apiUrl}/health/ready`,
      reuseExistingServer: true,
      timeout: 180_000,
    },
    {
      command: webCommand,
      cwd: `${root}/apps/web`,
      url: webUrl,
      env: { APP_ENV: "development", API_BASE_URL: apiUrl, SITE_URL: webUrl, SESSION_SECRET: "local-development-only-session-secret-0000" },
      reuseExistingServer: true,
      timeout: 120_000,
    },
  ],
});
