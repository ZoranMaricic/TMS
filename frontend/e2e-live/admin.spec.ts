import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { tr } from '../test/tr';
import { ADMIN_URL } from '../playwright.live.config';

/**
 * Platform admin against the real API: sign in → create a company → its first admin signs in on the company's host →
 * deactivate → that sign-in is refused. Locally the server's host suffix is `localhost`, so the company gets
 * `{key}.localhost` (browsers resolve *.localhost to this machine); the office dev server on :5283 serves it and proxies
 * /api with that Host.
 * Platform admin credentials: TMS_PLATFORM_ADMIN_EMAIL / TMS_PLATFORM_ADMIN_PASSWORD (local seed defaults below).
 */
const OFFICE_PORT = 5283;
const load = (p: string) => JSON.parse(readFileSync(new URL(`../${p}`, import.meta.url), 'utf8')) as object;
const admin = load('apps/admin/src/locales/en.json');
const common = load('packages/ui/src/i18n/locales/en.json');
const a = (k: string, p?: Record<string, string | number>) => tr(admin, 'en', k, p);
const c = (k: string, p?: Record<string, string | number>) => tr(common, 'en', k, p);
// Local demo seed only (backend/seed); override with env for other environments.
const PLATFORM = { email: process.env.TMS_PLATFORM_ADMIN_EMAIL ?? 'platform@primer.example', password: process.env.TMS_PLATFORM_ADMIN_PASSWORD ?? 'Demo123!' };
const stamp = Date.now().toString(36).slice(-6);
const key = `e2e-${stamp}`;
const companyAdmin = { email: `admin@${key}.example`, password: `E2e-${stamp}-Lozinka-9` };

async function companySignIn(page: Page) {
  const base = `http://${key}.localhost:${OFFICE_PORT}`;
  await page.goto(base);
  await page.getByLabel(c('auth.email')).fill(companyAdmin.email);
  await page.getByLabel(c('auth.password')).fill(companyAdmin.password);
  await page.getByRole('button', { name: c('auth.submit') }).click();
}

test('platform admin: create a company, its admin signs in on its host, deactivate blocks sign-in', async ({ browser }) => {
  const ctx = await browser.newContext({ baseURL: ADMIN_URL });
  await ctx.addInitScript(() => localStorage.setItem('tms-lang', 'en'));
  const page = await ctx.newPage();
  const probe = await page.request.get(`${ADMIN_URL}/api/platform/auth/me`);
  test.skip([404, 405, 501].includes(probe.status()), `backend does not serve /api/platform yet (${probe.status()})`);

  await page.goto('/');
  await page.getByLabel(c('auth.email')).fill(PLATFORM.email);
  await page.getByLabel(c('auth.password')).fill(PLATFORM.password);
  await page.getByRole('button', { name: c('auth.submit') }).click();
  await expect(page.getByRole('heading', { level: 1, name: a('companies.title') })).toBeVisible();

  await page.getByRole('link', { name: a('companies.new') }).click();
  await page.getByLabel(a('newCompany.name')).fill(`E2E Prevoz ${stamp}`);
  await page.getByLabel(a('newCompany.key')).fill(key);
  await page.getByLabel(a('newCompany.email')).fill(companyAdmin.email);
  await page.getByLabel(a('newCompany.adminName')).fill('E2E Admin');
  await page.getByLabel(a('newCompany.password'), { exact: true }).fill(companyAdmin.password);
  await page.getByRole('button', { name: a('newCompany.submit') }).click();
  const done = page.getByTestId('company-created');
  await expect(done).toBeVisible({ timeout: 60_000 });
  await expect(done).toContainText(`http://${key}.localhost`);
  await expect(done).toContainText(`http://${key}-driver.localhost`);

  await page.getByRole('link', { name: a('newCompany.openCompany') }).click();
  await expect(page.getByRole('heading', { level: 1, name: `E2E Prevoz ${stamp}` })).toBeVisible();
  await expect(page.getByTestId('company-hosts')).toContainText(`${key}.localhost`);

  const company = await browser.newPage();
  await company.addInitScript(() => localStorage.setItem('tms-lang', 'en'));
  await companySignIn(company);
  await expect(company.getByRole('button', { name: /^Profile: E2E Admin/ })).toBeVisible();
  await company.close();

  await page.getByRole('button', { name: a('company.deactivate') }).click();
  await page.getByRole('dialog', { name: a('company.deactivateTitle', { name: `E2E Prevoz ${stamp}` }) }).getByRole('button', { name: a('company.deactivate') }).click();
  await expect(page.getByText(a('company.deactivated', { name: `E2E Prevoz ${stamp}` }))).toBeVisible();

  // every request on a deactivated company's host gets 403 tenant_deactivated: no sign-in form, a clear notice instead
  const blocked = await browser.newPage();
  await blocked.addInitScript(() => localStorage.setItem('tms-lang', 'en'));
  await blocked.goto(`http://${key}.localhost:${OFFICE_PORT}`);
  await expect(blocked.getByRole('heading', { level: 1, name: c('states.deactivatedTitle') })).toBeVisible();
  await expect(blocked.getByText(c('states.deactivatedBodyNamed', { company: `E2E Prevoz ${stamp}` }))).toBeVisible();
  await expect(blocked.getByLabel(c('auth.email'))).toHaveCount(0);
  const login = await blocked.request.post(`http://${key}.localhost:${OFFICE_PORT}/api/auth/login`, { data: companyAdmin });
  expect(login.status()).toBe(403);
  await blocked.close();
  await ctx.close();
});
