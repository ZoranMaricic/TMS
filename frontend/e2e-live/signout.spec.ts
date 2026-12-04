import { expect, test } from '@playwright/test';
import { USERS } from './session';

/** Office: sign in through the form, sign out from the sidebar profile menu, and the server session is gone. */
const OFFICE = 'http://localhost:5283';
// Seeded demo password from backend/seed/demo-users.json (local demo database only).
const PASSWORD = 'Demo123!';

test('office: sign in, sign out from the profile menu, then /api/auth/me answers 401', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('tms-lang', 'en'));
  await page.goto(OFFICE);
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
  await page.getByLabel('Email').fill(USERS.dispatcher);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  const profile = page.getByRole('button', { name: /^Profile: / });
  await expect(profile).toBeVisible();
  expect((await page.request.get(`${OFFICE}/api/auth/me`)).status()).toBe(200);

  await profile.click();
  await page.getByRole('dialog').getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
  await expect(profile).toHaveCount(0);
  expect((await page.request.get(`${OFFICE}/api/auth/me`)).status()).toBe(401);

  await page.reload();
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
});
