import { expect, test } from '@playwright/test';
import { COMBOS, seedPrefs, shot, t as tt } from './helpers';

const T = (lang: 'sr-Latn' | 'en') => ({
  overview: tt('office', lang, 'overview.title'),
  urgent: tt('office', lang, 'overview.urgency.urgent'),
  money: lang === 'en' ? 'EUR 1,240.00' : '1.240,00 EUR',
});
const so = (key: string, params?: Record<string, string | number>) => tt('office', 'sr-Latn', key, params);
const sc = (key: string, params?: Record<string, string | number>) => tt('common', 'sr-Latn', key, params);
const eo = (key: string, params?: Record<string, string | number>) => tt('office', 'en', key, params);
const ec = (key: string, params?: Record<string, string | number>) => tt('common', 'en', key, params);

const SCREENS = [
  { name: '01-quote', path: '/sales/inquiries/U-0093' },
  { name: '02-new-order', path: '/sales/orders/N-2026-0184/draft' },
  { name: '03-today', path: '/' },
  { name: '05-orders', path: '/orders' },
  { name: '06-trips', path: '/trips' },
  { name: '07-trip-detail', path: '/trips?trip=T-0415' },
  { name: '04-dispatch', path: '/dispatch' },
  { name: '08-order', path: '/orders/N-2026-0184' },
  { name: '09-settlement', path: '/finance/settlements/T-0412' },
  { name: '10-invoice-draft', path: '/finance/invoices/draft/N-2026-0184' },
  { name: '11-collection', path: '/finance/invoices/F-2026-0104' },
];

for (const combo of COMBOS) {
  test.describe(`office · ${combo.lang} · ${combo.theme}`, () => {
    test.beforeEach(async ({ page }) => seedPrefs(page, combo));

    test('applies theme before paint, sets <html lang>, renders all 11 screens', async ({ page }) => {
      const t = T(combo.lang);
      const errors: string[] = [];
      page.on('pageerror', (e) => errors.push(e.message));
      await page.goto('/');
      await expect(page.getByRole('heading', { level: 1, name: t.overview })).toBeVisible();
      await expect(page.locator('html')).toHaveAttribute('lang', combo.lang);
      await expect(page.locator('html')).toHaveClass(combo.theme === 'dark' ? /dark/ : /^(?!.*dark)/);
      await expect(page.getByTestId('exception-row').first()).toContainText(t.urgent);

      for (const s of SCREENS) {
        await page.goto(s.path);
        await expect(page.locator('main h1').first()).toBeVisible();
        await expect(page.locator('[role="status"][aria-live="polite"] .sr-only')).toHaveCount(0); // skeleton gone
        await page.screenshot({ path: shot('office', s.name, combo), fullPage: true });
      }
      await page.goto('/orders/N-2026-0184');
      await expect(page.getByText(t.money).first()).toBeVisible();
      expect(errors).toEqual([]);
    });
  });
}

test('planner: 409 keeps the draft, fixes via buttons, confirm with P', async ({ page }) => {
  await seedPrefs(page, { lang: 'sr-Latn', theme: 'light' });
  await page.goto('/dispatch');
  await expect(page.getByText(so('problem.segment_capacity_exceeded', { segment: 'B → C', load: 14, limit: 13, unit: so('enum.unit.pallets') }))).toBeVisible();
  await page.keyboard.press('p');
  await expect(page.getByText(so('dispatch.confirm.rejectedTitle'))).toBeVisible();
  await expect(page.getByText(new RegExp(`${sc('states.requestId', { id: '' })}req_`)).first()).toBeVisible();
  await page.getByRole('button', { name: so('dispatch.problem.moveTo', { trip: 'T-0416' }) }).click();
  await page.getByRole('button', { name: new RegExp(so('dispatch.vehicle.replace')) }).click();
  await page.getByRole('menuitem', { name: /NS-456-BB/ }).click();
  await expect(page.getByText(new RegExp(so('dispatch.noProblems')))).toBeVisible();
  await page.keyboard.press('p');
  await expect(page.getByText(new RegExp(so('dispatch.toast.confirmed', { trip: 'T-0415', version: 4 })))).toBeVisible();
  await expect(page.getByTestId('trip-T-0415')).toContainText(so('dispatch.trip.confirmed'));
});

test('Ctrl+K global search opens an order; N opens a new order draft; skip link works', async ({ page }) => {
  await seedPrefs(page, { lang: 'sr-Latn', theme: 'light' });
  await page.goto('/');
  await expect(page.getByRole('heading', { level: 1, name: so('overview.title') })).toBeVisible();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: sc('skipLink') })).toBeFocused();
  await page.keyboard.press('Control+k');
  await page.getByRole('combobox', { name: so('search.label') }).fill('0184');
  await expect(page.getByRole('option', { name: /N-2026-0184/ })).toBeVisible();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/orders\/N-2026-0184$/);
  await expect(page.getByRole('button', { name: so('order.issueFinalInvoice') })).toHaveAttribute('aria-disabled', 'true');
  await expect(page.getByRole('button', { name: so('order.issueFinalInvoice') })).toHaveAccessibleDescription(so('order.blockers.missingPod', { leg: 2 }));
  await page.locator('main').click({ position: { x: 5, y: 5 } });
  await page.keyboard.press('n');
  await expect(page).toHaveURL(/\/sales\/orders\/N-2026-\d+\/draft$/);
  await expect(page.getByLabel(so('draft.fields.client'), { exact: true })).toBeVisible();
});

test('order to cash: issue invoice, apply payment, order closed', async ({ page }) => {
  await seedPrefs(page, { lang: 'en', theme: 'dark' });
  await page.goto('/finance/invoices/draft/N-2026-0184');
  await page.getByRole('button', { name: eo('invoiceDraft.issue') }).click();
  await expect(page).toHaveURL(/F-2026-0104$/);
  await page.getByRole('button', { name: eo('invoice.apply') }).click();
  await expect(page.getByText(eo('invoice.orderClosed', { order: 'N-2026-0184' }))).toBeVisible();
});

test('error state shows the request id', async ({ page }) => {
  await seedPrefs(page, { lang: 'sr-Latn', theme: 'light' });
  await page.goto('/orders/N-0000');
  await expect(page.getByRole('alert')).toContainText(sc('states.errorTitle'));
  await expect(page.getByTestId('request-id')).toContainText(`${sc('states.requestId', { id: '' })}req_`);
});

test('no-permission state on Fleet', async ({ page }) => {
  await seedPrefs(page, { lang: 'en', theme: 'light' });
  await page.goto('/fleet');
  await expect(page.getByText(ec('states.noPermissionTitle'))).toBeVisible();
  await expect(page.getByText(eo('permissions.fleetRead'), { exact: false })).toBeVisible();
});

test('mock parity: blank order, cancel saga, revenue, tax + PDF, company settings, carrier invoice, platform', async ({ page }) => {
  await seedPrefs(page, { lang: 'en', theme: 'light' });
  const toast = (text: string) => expect(page.locator('div.fixed[role="status"]').getByText(text).first()).toBeVisible();

  await page.goto('/sales/orders/new');
  await expect(page).toHaveURL(/\/sales\/orders\/N-2026-\d+\/draft$/);
  await page.getByLabel(eo('draft.fields.client'), { exact: true }).selectOption('p-beta');
  await page.getByLabel(eo('draft.lineDescription', { n: 1 })).fill('Transport');
  await page.getByLabel(/^Amount/).fill('500');
  await page.getByRole('button', { name: eo('draft.saveDraft') }).click();
  await toast(eo('draft.saved'));
  await expect(page.getByTestId('readiness')).toContainText(eo('draft.ready.client'));

  await page.goto('/orders/N-2026-0179');
  await page.getByRole('button', { name: eo('process.cancel') }).click();
  await page.getByRole('dialog').getByRole('button', { name: eo('process.confirmCancel') }).click();
  await expect(page.getByTestId('process-state')).toHaveText(eo('process.state.cancelled'));

  await page.goto('/orders/N-2026-0184');
  const rev = page.locator('section', { has: page.getByRole('heading', { name: eo('revenue.title') }) });
  await rev.getByLabel(eo('revenue.rule')).selectOption('palletKm');
  await rev.getByRole('button', { name: eo('revenue.preview') }).click();
  await expect(rev.getByRole('columnheader', { name: eo('revenue.cols.preview') })).toBeVisible();

  await page.goto('/finance/invoices/draft/N-2026-0184');
  await expect(page.getByTestId('tax-line')).toContainText(eo('tax.kind.exempt'));
  await page.goto('/finance/invoices/F-2026-0104');
  const href = await page.getByTestId('pdf-en').getAttribute('href');
  expect(href).toContain('language=en');

  await page.goto('/settings');
  await expect(page.getByText('vat_standard')).toBeVisible();

  await page.goto('/finance/settlements/T-0412');
  await page.getByLabel(eo('settlement.invoiceNumber')).fill('UF-1');
  await page.getByLabel(eo('settlement.invoiceAmount')).fill('720');
  await page.getByRole('button', { name: eo('settlement.linkInvoice') }).click();
  await expect(page.getByRole('status').filter({ hasText: 'UF-1' }).first()).toBeVisible();

  await page.goto('/platform');
  await page.getByLabel(eo('platform.key')).fill('dev-platform-key');
  await page.getByRole('button', { name: eo('platform.continue') }).click();
  await expect(page.getByTestId('tenants')).toContainText('demo');
});

const NEW_SCREENS = [
  { name: '12-blank-order', path: '/sales/orders/new' },
  { name: '13-order-process-revenue', path: '/orders/N-2026-0184' },
  { name: '14-order-documents-per-leg', path: '/orders/N-2026-0184?tab=documents' },
  { name: '15-invoice-tax', path: '/finance/invoices/draft/N-2026-0184' },
  { name: '16-settlement-incoming', path: '/finance/settlements/T-0412' },
  { name: '17-company-settings', path: '/settings' },
  { name: '18-platform', path: '/platform' },
];

for (const combo of COMBOS) {
  test(`new screens render · ${combo.lang} · ${combo.theme}`, async ({ page }) => {
    const errors: string[] = [];
    page.on('pageerror', (e) => errors.push(e.message));
    await seedPrefs(page, combo);
    for (const s of NEW_SCREENS) {
      await page.goto(s.path);
      await expect(page.locator('main h1').first()).toBeVisible();
      await expect(page.locator('[role="status"][aria-live="polite"] .sr-only')).toHaveCount(0);
      await expect(page.locator('main .animate-pulse')).toHaveCount(0);
      await page.screenshot({ path: shot('office', s.name, combo), fullPage: true });
    }
    expect(errors).toEqual([]);
  });
}

test('orders list: quick view, filters, columns, saved view, bulk owner, side detail', async ({ page }) => {
  await seedPrefs(page, { lang: 'en', theme: 'light' });
  await page.goto('/orders');
  const rows = page.locator('main tbody tr');
  await expect(rows).toHaveCount(13);
  await page.getByRole('button', { name: new RegExp(`^${eo('orders.quick.problem')}`) }).click();
  await expect(rows).toHaveCount(6);
  await expect(page).toHaveURL(/quick=problem/);
  await page.getByRole('button', { name: new RegExp(`^${eo('orders.quick.all')}`) }).click();

  await page.getByRole('button', { name: eo('orders.filters'), exact: true }).click();
  await page.getByLabel(eo('orders.adv.transportMode')).selectOption('export');
  await page.getByRole('button', { name: eo('orders.done') }).click();
  await expect(rows).toHaveCount(7);

  await page.getByRole('button', { name: new RegExp(`^${eo('list.columns')}`) }).click();
  await page.getByRole('checkbox', { name: eo('orders.cols.owner') }).check();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('columnheader', { name: eo('orders.cols.owner') })).toBeVisible();

  await page.getByRole('button', { name: new RegExp(eo('list.views.default')) }).click();
  await page.getByRole('menuitem', { name: eo('list.views.saveCurrent') }).click();
  await page.getByLabel(eo('list.views.name')).fill('Export');
  await page.getByRole('button', { name: eo('list.views.save') }).click();
  await expect(page).toHaveURL(/view=/);

  await page.getByRole('checkbox', { name: eo('list.selectRow', { name: 'N-2026-0184' }) }).check();
  await expect(page.getByText(eo('orders.bulk.selected', { count: 1 }))).toBeVisible();
  await page.getByRole('button', { name: eo('orders.bulk.changeOwner') }).click();
  await page.getByRole('dialog').getByLabel(eo('orders.cols.owner')).selectOption({ label: 'N. Ilić' });
  await page.getByRole('dialog').getByRole('button', { name: eo('orders.bulk.apply') }).click();
  await expect(page.getByText(eo('orders.bulk.ownerDone', { count: 1 }))).toBeVisible();

  await page.getByRole('button', { name: eo('list.openDetail', { name: 'N-2026-0184' }) }).click();
  const drawer = page.getByRole('dialog');
  await expect(drawer).toContainText('N-2026-0184');
  await page.screenshot({ path: 'screenshots/office/05b-orders-detail--en--light.png' });
  await drawer.getByRole('link', { name: eo('orders.drawer.openOrder') }).click();
  await expect(page).toHaveURL(/\/orders\/N-2026-0184$/);
});

test('notifications: unread badge, mark all read', async ({ page }) => {
  await seedPrefs(page, { lang: 'en', theme: 'light' });
  await page.goto('/');
  await page.getByTestId('bell').click();
  const panel = page.getByTestId('notifications');
  await expect(panel.getByTestId('notification')).toHaveCount(6);
  await panel.getByRole('button', { name: eo('notifications.markAll') }).click();
  await expect(page.getByTestId('bell')).toHaveAccessibleName(eo('notifications.open'));
});
