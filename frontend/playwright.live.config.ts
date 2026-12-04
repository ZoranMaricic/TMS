import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end flows against the REAL backend (VITE_API_MOCKS=false), every write included.
 * Requires the API on http://localhost:5090 (override with TMS_API_URL). The global setup reseeds the demo
 * database first, so the suite is repeatable. Run with `pnpm test:e2e:live`.
 */
const OFFICE = 5283;
const DRIVER = 5284;
const ADMIN = 5285;
const API = process.env.TMS_API_URL ?? 'http://localhost:5090';

export default defineConfig({
  testDir: './e2e-live',
  timeout: 90_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  globalSetup: './e2e-live/global-setup.ts',
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report-live' }]],
  use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 1000 }, baseURL: `http://localhost:${OFFICE}`, trace: 'retain-on-failure' },
  webServer: [
    {
      command: `pnpm --filter @tms/office exec vite --port ${OFFICE} --strictPort --bypass-lock`,
      port: OFFICE,
      reuseExistingServer: !process.env.CI,
      env: { VITE_API_MOCKS: 'false', VITE_API_PROXY_TARGET: API },
    },
    {
      command: `pnpm --filter @tms/driver exec vite --port ${DRIVER} --strictPort --bypass-lock`,
      port: DRIVER,
      reuseExistingServer: !process.env.CI,
      env: { VITE_API_MOCKS: 'false', VITE_API_PROXY_TARGET: API },
    },
    {
      command: `pnpm --filter @tms/admin exec vite --port ${ADMIN} --strictPort --bypass-lock`,
      port: ADMIN,
      reuseExistingServer: !process.env.CI,
      env: { VITE_API_MOCKS: 'false', VITE_API_PROXY_TARGET: API },
    },
  ],
});

export const DRIVER_URL = `http://localhost:${DRIVER}`;
export const ADMIN_URL = `http://localhost:${ADMIN}`;
export const API_URL = API;
