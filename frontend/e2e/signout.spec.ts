import { expect, test } from '@playwright/test';
import { COMBOS, seedPrefs, shot, t } from './helpers';

/** Office sign-out from the profile menu at the bottom of the sidebar (mock API). */
for (const combo of COMBOS) {
  test(`profile menu and sign-out · ${combo.lang} · ${combo.theme}`, async ({ page }) => {
    const o = (key: string, p?: Record<string, string | number>) => t('office', combo.lang, key, p);
    await seedPrefs(page, combo);
    await page.goto('/');
    const role = o('roles.dispatcher');
    await page.getByRole('button', { name: o('nav.profile', { name: 'Ana Marković', role }) }).click();
    const menu = page.getByRole('dialog');
    await expect(menu.getByTestId('profile-menu')).toContainText(o('nav.profileScope', { scope: 'Primer firma d.o.o.' }));
    const signOut = menu.getByRole('button', { name: o('nav.signOut') });
    await expect(signOut).toBeVisible();
    await page.screenshot({ path: shot('office', '25-profile-menu', combo) });

    await signOut.click();
    await expect(page.getByRole('heading', { name: t('common', combo.lang, 'auth.title') })).toBeVisible();
    await expect(page.getByRole('navigation', { name: o('nav.label') })).toHaveCount(0);
  });
}

test('sign-out works with the rail collapsed and by keyboard, then signing in again restores the app', async ({ page }) => {
  await seedPrefs(page, COMBOS[0]!.lang === 'en' ? COMBOS[0]! : COMBOS.find((c) => c.lang === 'en')!);
  await page.addInitScript(() => localStorage.setItem('tms-rail', 'collapsed'));
  await page.goto('/');
  const trigger = page.getByRole('button', { name: /^Profile: / });
  await trigger.focus();
  await page.keyboard.press('Enter');
  const signOut = page.getByRole('dialog').getByRole('button', { name: 'Sign out' });
  await signOut.focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
  await page.getByLabel('Email').fill('ana@primer.example');
  await page.getByLabel('Password').fill('any');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('button', { name: /^Profile: / })).toBeVisible();
});
