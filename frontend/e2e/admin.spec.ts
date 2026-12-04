import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { COMBOS, seedPrefs, shot, type Combo } from './helpers';
import { tr } from '../test/tr';

/** Platform admin app (apps/admin) against its MSW mocks. A full reload resets the mock, so tests navigate in-app. */
const load = (p: string) => JSON.parse(readFileSync(new URL(`../${p}`, import.meta.url), 'utf8')) as object;
const LOC = { en: load('apps/admin/src/locales/en.json'), 'sr-Latn': load('apps/admin/src/locales/sr-Latn.json') };
const COMMON = { en: load('packages/ui/src/i18n/locales/en.json'), 'sr-Latn': load('packages/ui/src/i18n/locales/sr-Latn.json') };
const a = (lang: Combo['lang'], k: string, p?: Record<string, string | number>) => tr(LOC[lang], lang, k, p);
const c = (lang: Combo['lang'], k: string, p?: Record<string, string | number>) => tr(COMMON[lang], lang, k, p);
const e = (k: string, p?: Record<string, string | number>) => a('en', k, p);
// Dev-only mock credentials from packages/api-client/src/mocks/platform.ts (MSW, never a real account).
const MOCK = { email: 'admin@svercer.example', password: 'Platforma-2026!' };

async function signIn(page: Page, lang: Combo['lang'] = 'en', password = MOCK.password) {
  await page.getByLabel(c(lang, 'auth.email')).fill(MOCK.email);
  await page.getByLabel(c(lang, 'auth.password')).fill(password);
  await page.getByRole('button', { name: c(lang, 'auth.submit') }).click();
  await expect(page.getByRole('heading', { level: 1, name: a(lang, 'companies.title') })).toBeVisible();
}
const nav = (page: Page, lang: Combo['lang'], key: string) => page.getByRole('navigation', { name: a(lang, 'nav.label') }).getByRole('link', { name: a(lang, `nav.${key}`) }).click();
const settled = async (page: Page) => expect(page.locator('main .animate-pulse')).toHaveCount(0);

for (const combo of COMBOS) {
  test(`admin screens · ${combo.lang} · ${combo.theme}`, async ({ page }) => {
    const errors: string[] = [];
    page.on('pageerror', (x) => errors.push(x.message));
    const l = combo.lang;
    await seedPrefs(page, combo);
    await page.goto('/');
    await expect(page.getByRole('heading', { name: a(l, 'signIn.title') })).toBeVisible();
    await page.screenshot({ path: shot('admin', '01-sign-in', combo) });
    await signIn(page, l);
    await expect(page.getByTestId('company-row')).toHaveCount(4);
    await page.screenshot({ path: shot('admin', '02-companies', combo), fullPage: true });

    await page.getByRole('link', { name: a(l, 'companies.new') }).click();
    await page.getByLabel(a(l, 'newCompany.name')).fill('Kovačević Logistika d.o.o.');
    await page.getByLabel(a(l, 'newCompany.email')).fill('admin@kovacevic.example');
    await page.getByLabel(a(l, 'newCompany.adminName')).fill('Marko Kovačević');
    await page.getByRole('button', { name: a(l, 'password.generate') }).click();
    await page.screenshot({ path: shot('admin', '03-new-company', combo), fullPage: true });
    await page.getByRole('button', { name: a(l, 'newCompany.submit') }).click();
    await expect(page.getByTestId('company-created')).toBeVisible();
    await page.screenshot({ path: shot('admin', '04-company-created', combo), fullPage: true });

    await page.getByRole('link', { name: a(l, 'newCompany.openCompany') }).click();
    await settled(page);
    await expect(page.getByTestId('company-hosts')).toContainText('kovacevic-logistika.svercer.com');
    await page.screenshot({ path: shot('admin', '05-company', combo), fullPage: true });

    await nav(page, l, 'demo');
    await expect(page.getByRole('heading', { level: 1, name: a(l, 'demo.title') })).toBeVisible();
    await page.screenshot({ path: shot('admin', '06-demo', combo), fullPage: true });
    await nav(page, l, 'admins');
    await expect(page.getByRole('heading', { level: 1, name: a(l, 'admins.title') })).toBeVisible();
    await expect(page.getByTestId('admin-row')).toHaveCount(2);
    await page.screenshot({ path: shot('admin', '07-admins', combo), fullPage: true });
    await page.getByRole('button', { name: a(l, 'profile.label', { name: 'Platform Admin' }) }).click();
    await expect(page.getByTestId('profile-menu')).toContainText(MOCK.email);
    await page.screenshot({ path: shot('admin', '08-profile-menu', combo) });
    expect(errors).toEqual([]);
  });
}

test.describe('admin flows (en)', () => {
  test.beforeEach(async ({ page }) => {
    await seedPrefs(page, COMBOS.find((x) => x.lang === 'en' && x.theme === 'light')!);
    await page.goto('/');
  });

  test('sign-in rejects a wrong password', async ({ page }) => {
    await page.getByLabel('Email').fill(MOCK.email);
    await page.getByLabel('Password').fill('wrong-password');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByText(c('en', 'errors.invalid_credentials'))).toBeVisible();
  });

  test('search companies by name, key or address', async ({ page }) => {
    await signIn(page);
    const search = page.getByLabel(e('companies.searchLabel'));
    await search.fill('drina-driver');
    await expect(page.getByTestId('company-row')).toHaveCount(1);
    await expect(page.getByTestId('company-row')).toContainText('Drina Express');
    await search.fill('nema-takve');
    await expect(page.getByText(e('companies.noMatch', { q: 'nema-takve' }))).toBeVisible();
  });

  test('create a company: live key checks, generated password shown once, addresses', async ({ page }) => {
    await signIn(page);
    await page.getByRole('link', { name: e('companies.new') }).click();
    await page.getByLabel(e('newCompany.name')).fill('Petrović Trans d.o.o.');
    const key = page.getByLabel(e('newCompany.key'));
    await expect(key).toHaveValue('petrovic-trans');
    await key.fill('admin');
    await expect(page.getByText(c('en', 'errors.tenant_key_reserved', { key: 'admin' }))).toBeVisible();
    await key.fill('petrovic');
    await expect(page.getByText(c('en', 'errors.tenant_exists', { key: 'petrovic' }))).toBeVisible();
    await key.fill('bad-');
    await expect(page.getByText(c('en', 'errors.invalid_tenant_key', { key: 'bad-' }))).toBeVisible();
    await key.fill('petrovic-sever');
    await expect(page.getByText('petrovic-sever-driver.svercer.com')).toBeVisible();

    await page.getByRole('button', { name: e('newCompany.submit') }).click();
    await expect(page.getByText(e('newCompany.emailInvalid'))).toBeVisible();
    await expect(page.getByText(e('newCompany.adminNameRequired'))).toBeVisible();
    await expect(page.getByLabel(e('newCompany.email'))).toBeFocused();

    await page.getByLabel(e('newCompany.email')).fill('admin@petrovic-sever.example');
    await page.getByLabel(e('newCompany.adminName')).fill('Jovana Petrović');
    await page.getByLabel(e('newCompany.password'), { exact: true }).fill('short');
    await expect(page.getByText(e('password.strength.weak'))).toBeVisible();
    await page.getByRole('button', { name: e('password.generate') }).click();
    const generated = await page.getByLabel(e('newCompany.password'), { exact: true }).inputValue();
    expect(generated).toHaveLength(18);
    await page.getByRole('button', { name: e('newCompany.submit') }).click();

    const done = page.getByTestId('company-created');
    await expect(done).toContainText('https://petrovic-sever.svercer.com');
    await expect(done).toContainText('https://petrovic-sever-driver.svercer.com');
    await expect(done.getByTestId('generated-password')).toHaveText(generated);
    await expect(done).toContainText(e('newCompany.httpsNote'));
    await nav(page, 'en', 'companies');
    await expect(page.getByTestId('company-row')).toHaveCount(5);
  });

  test('company detail: edit name and hosts, deactivate and activate with confirmation', async ({ page }) => {
    await signIn(page);
    await page.getByRole('link', { name: 'Drina Express d.o.o.' }).click();
    await settled(page);
    await page.getByLabel(e('newCompany.name')).fill('Drina Express Logistika d.o.o.');
    await page.getByLabel(e('company.hosts')).fill('drina.svercer.com\ndrina-driver.svercer.com\nnot_a_host');
    await page.getByRole('button', { name: e('company.save') }).click();
    await expect(page.getByText(c('en', 'errors.invalid_host', { host: 'not_a_host' }))).toBeVisible();
    await page.getByLabel(e('company.hosts')).fill('drina.svercer.com\npetrovic.svercer.com');
    await page.getByRole('button', { name: e('company.save') }).click();
    await expect(page.getByText(c('en', 'errors.host_taken', { host: 'petrovic.svercer.com' }))).toBeVisible();
    await page.getByLabel(e('company.hosts')).fill('drina.svercer.com\ndrina-vozac.svercer.com');
    await page.getByRole('button', { name: e('company.save') }).click();
    await expect(page.getByText(e('company.saved', { name: 'Drina Express Logistika d.o.o.' }))).toBeVisible();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Drina Express Logistika d.o.o.');
    await expect(page.getByTestId('company-hosts')).toContainText('drina-vozac.svercer.com');

    await page.getByRole('button', { name: e('company.deactivate') }).click();
    const dialog = page.getByRole('dialog', { name: e('company.deactivateTitle', { name: 'Drina Express Logistika d.o.o.' }) });
    await expect(dialog).toContainText(e('company.deactivateBody', { name: 'Drina Express Logistika d.o.o.' }));
    await dialog.getByRole('button', { name: e('company.deactivate') }).click();
    await expect(page.getByText(e('company.deactivated', { name: 'Drina Express Logistika d.o.o.' }))).toBeVisible();
    await expect(page.getByText(e('status.deactivated'), { exact: true }).first()).toBeVisible();
    await page.getByRole('button', { name: e('company.activate') }).click();
    await page.getByRole('dialog').getByRole('button', { name: e('company.activate') }).click();
    await expect(page.getByText(e('company.activated', { name: 'Drina Express Logistika d.o.o.' }))).toBeVisible();
  });

  test('demo reset needs the typed word', async ({ page }) => {
    await signIn(page);
    await nav(page, 'en', 'demo');
    await page.getByRole('button', { name: e('demo.reset') }).click();
    await expect(page.getByText(e('demo.confirmMismatch', { word: 'demo' }))).toBeVisible();
    await page.getByLabel(e('demo.confirmLabel', { word: 'demo' })).fill('demo');
    await page.getByRole('button', { name: e('demo.reset') }).click();
    await expect(page.getByText(e('demo.done', { seconds: '1.8' }))).toBeVisible();
  });

  test('platform admins: add one, change my password, sign out and in with the new password', async ({ page }) => {
    await signIn(page);
    await nav(page, 'en', 'admins');
    await page.getByRole('button', { name: e('admins.add') }).click();
    let dialog = page.getByRole('dialog', { name: e('admins.addTitle') });
    await dialog.getByLabel(e('newCompany.email')).fill('ops@svercer.example');
    await dialog.getByLabel(e('newCompany.adminName')).fill('Ops 2');
    await dialog.getByLabel(e('newCompany.password'), { exact: true }).fill('Dugacka-Lozinka-9');
    await dialog.getByRole('button', { name: e('admins.addSubmit') }).click();
    await expect(dialog.getByText(c('en', 'errors.email_taken', { email: 'ops@svercer.example' }))).toBeVisible();
    await dialog.getByLabel(e('newCompany.email')).fill('nina@svercer.example');
    await dialog.getByRole('button', { name: e('admins.addSubmit') }).click();
    await expect(page.getByRole('dialog', { name: e('admins.addedTitle') })).toBeVisible();
    await page.getByRole('button', { name: e('admins.done') }).click();
    await expect(page.getByTestId('admin-row')).toHaveCount(3);

    await page.getByRole('button', { name: e('password.change') }).click();
    dialog = page.getByRole('dialog', { name: e('password.changeTitle') });
    await dialog.getByLabel(e('password.current')).fill('wrong-one');
    await dialog.getByLabel(e('password.new'), { exact: true }).fill('Nova-Lozinka-2027');
    await dialog.getByLabel(e('password.repeat')).fill('Nova-Lozinka-2027');
    await dialog.getByRole('button', { name: e('password.save') }).click();
    await expect(dialog.getByText(c('en', 'errors.current_password_invalid'))).toBeVisible();
    await dialog.getByLabel(e('password.current')).fill(MOCK.password);
    await dialog.getByRole('button', { name: e('password.save') }).click();
    await expect(page.getByText(e('password.changed'))).toBeVisible();

    await page.getByRole('button', { name: e('profile.label', { name: 'Platform Admin' }) }).click();
    await page.getByRole('button', { name: e('profile.signOut') }).click();
    await expect(page.getByRole('heading', { name: e('signIn.title') })).toBeVisible();
    await page.getByLabel('Email').fill(MOCK.email);
    await page.getByLabel('Password').fill(MOCK.password);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByText(c('en', 'errors.invalid_credentials'))).toBeVisible();
    await page.getByLabel('Password').fill('Nova-Lozinka-2027');
    await page.getByRole('button', { name: 'Sign in' }).click();
    // back on the page where the session ended
    await expect(page.getByRole('heading', { level: 1, name: e('admins.title') })).toBeVisible();
  });

  test('keyboard: profile menu opens and signs out', async ({ page }) => {
    await signIn(page);
    await page.getByRole('button', { name: e('profile.label', { name: 'Platform Admin' }) }).focus();
    await page.keyboard.press('Enter');
    await page.getByRole('button', { name: e('profile.signOut') }).focus();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: e('signIn.title') })).toBeVisible();
  });
});
