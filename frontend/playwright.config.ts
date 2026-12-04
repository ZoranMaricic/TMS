import { defineConfig, devices } from '@playwright/test';

// Dedicated ports so e2e never collides with a running `pnpm dev`.
const OFFICE = 5273;
const DRIVER = 5274;
const ADMIN = 5275;

export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: true,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: { trace: 'retain-on-failure' },
  projects: [
    { name: 'office', testMatch: /(office|modules|signout)\.spec\.ts/, use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 1000 }, baseURL: `http://localhost:${OFFICE}` } },
    { name: 'admin', testMatch: /admin\.spec\.ts/, use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 1000 }, baseURL: `http://localhost:${ADMIN}` } },
    { name: 'driver', testMatch: /driver\.spec\.ts/, use: { ...devices['Pixel 7'], viewport: { width: 390, height: 844 }, baseURL: `http://localhost:${DRIVER}` } },
  ],
  webServer: [
    { command: `pnpm --filter @tms/office exec vite --port ${OFFICE} --strictPort --bypass-lock`, port: OFFICE, reuseExistingServer: !process.env.CI, env: { VITE_API_MOCKS: 'true' } },
    { command: `pnpm --filter @tms/driver exec vite --port ${DRIVER} --strictPort --bypass-lock`, port: DRIVER, reuseExistingServer: !process.env.CI, env: { VITE_API_MOCKS: 'true' } },
    { command: `pnpm --filter @tms/admin exec vite --port ${ADMIN} --strictPort --bypass-lock`, port: ADMIN, reuseExistingServer: !process.env.CI, env: { VITE_API_MOCKS: 'true' } },
  ],
});
