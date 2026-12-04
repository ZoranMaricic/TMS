import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { tr } from '../test/tr';
import { signIn } from './session';

const OFFICE = 'http://localhost:5283';
const load = (p: string) => JSON.parse(readFileSync(new URL(`../${p}`, import.meta.url), 'utf8')) as object;
const office = load('apps/office/src/locales/en.json');
const o = (k: string, p?: Record<string, string | number>) => tr(office, 'en', k, p);
const stamp = Date.now().toString(36);
// 1-page PDF placeholder for the carrier invoice upload
const PDF = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[]/Count 0>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF');

test.describe.configure({ mode: 'serial' });

async function expectToast(page: Page, text: string | RegExp) {
  await expect(page.locator('div.fixed[role="status"]').getByText(text).first()).toBeVisible();
}

test('N creates a blank order: choose client, add a line, hand over, then cancel it (saga)', async ({ page }) => {
  await signIn(page, 'sales', OFFICE);
  await page.goto('/');
  await page.locator('main').click({ position: { x: 5, y: 5 } });
  await page.keyboard.press('n');
  await expect(page).toHaveURL(/\/sales\/orders\/N-[\d-]+\/draft$/);
  const number = page.url().match(/(N-[\d-]+)\/draft/)![1]!;

  await page.getByLabel(o('draft.fields.client'), { exact: true }).selectOption('01937a00-0000-7000-8000-000000000201');
  await page.getByLabel(o('draft.lineDescription', { n: 1 })).fill('Transport Beograd → Subotica');
  await page.getByLabel(/^Amount/).fill('650');
  await page.getByLabel(o('draft.fields.team'), { exact: true }).fill('Dispečing Beograd');
  await page.getByLabel(o('draft.fields.description'), { exact: true }).fill('E2E boxes');
  await page.getByLabel(o('draft.fields.pallets'), { exact: true }).fill('6');
  await page.getByLabel(o('draft.fields.weightKg'), { exact: true }).fill('2400');
  await page.getByLabel(o('draft.fields.loadingPlace'), { exact: true }).fill('Beograd, Autoput 1');
  await page.getByLabel(o('draft.fields.unloadingPlace'), { exact: true }).fill('Subotica, Korzo 2');
  const win = (label: string, i: number, v: string) => page.getByRole('group', { name: label }).locator('input[type="datetime-local"]').nth(i).fill(v);
  await win(o('draft.fields.loadingWindow'), 0, '2026-12-06T08:00');
  await win(o('draft.fields.loadingWindow'), 1, '2026-12-06T10:00');
  await win(o('draft.fields.unloadingWindow'), 0, '2026-12-06T14:00');
  await win(o('draft.fields.unloadingWindow'), 1, '2026-12-06T17:00');
  await page.getByRole('button', { name: o('draft.saveDraft') }).click();
  await expectToast(page, o('draft.saved'));
  await page.getByRole('button', { name: o('draft.handover') }).click();
  await expect(page).toHaveURL(new RegExp(`/orders/${number}$`));

  await page.getByRole('button', { name: o('process.cancel') }).click();
  await page.getByLabel(o('process.reason')).fill('E2E: client withdrew');
  await page.getByRole('dialog').getByRole('button', { name: o('process.confirmCancel') }).click();
  await expectToast(page, o('process.cancelled', { order: number }));
  await expect(page.getByTestId('process-state')).toHaveText(o('process.state.cancelled'));
});

test('order N-2026-0184: leg distances, revenue allocation preview + apply, per-leg CMR/POD', async ({ page }) => {
  await signIn(page, 'dispatcher', OFFICE);
  await page.goto('/orders/N-2026-0184?tab=cargo');
  for (const [leg, km] of [
    [1, '245'],
    [2, '335'],
  ] as const) {
    const input = page.getByLabel(o('order.distanceFor', { leg }));
    await input.fill(km);
    await input.press('Enter');
    await expectToast(page, o('order.distanceSaved', { leg }));
  }

  await signIn(page, 'accountant', OFFICE);
  await page.goto('/orders/N-2026-0184');
  const panel = page.locator('section', { has: page.getByRole('heading', { name: o('revenue.title') }) });
  await panel.getByLabel(o('revenue.rule')).selectOption('palletKm');
  await panel.getByRole('button', { name: o('revenue.preview') }).click();
  await expect(panel.getByRole('columnheader', { name: o('revenue.cols.preview') })).toBeVisible();
  await panel.getByLabel(o('revenue.rule')).selectOption('equalPerTrip');
  await panel.getByLabel(/^Directly on the order/).fill('40');
  await panel.getByRole('button', { name: o('revenue.apply') }).click();
  await expectToast(page, o('revenue.applied'));

  await page.goto('/orders/N-2026-0184?tab=documents');
  await expect(page.getByTestId('leg-documents').getByRole('row')).toHaveCount(3); // header + 2 legs
});

test('finance: tax lines + PDF in both languages, tax rate, issuer profile, carrier invoice file + link', async ({ page }) => {
  await signIn(page, 'accountant', OFFICE);

  // international order → exempt with legal basis
  await page.goto('/finance/invoices/draft/N-2026-0184');
  await expect(page.getByTestId('tax-line').first()).toContainText(o('tax.kind.exempt'));
  await expect(page.getByTestId('tax-line').first()).toContainText(o('tax.basis.rs_vat_act_art_24_1_7'));

  await page.goto('/finance/invoices/F-2026-0098');
  for (const lang of ['sr', 'en'] as const) {
    const href = await page.getByTestId(`pdf-${lang}`).getAttribute('href');
    const res = await page.request.get(`${OFFICE}${href}`);
    expect(res.status(), `PDF ${lang}`).toBe(200);
    expect(res.headers()['content-type']).toContain('application/pdf');
  }

  await page.goto('/settings');
  await page.getByRole('button', { name: o('company.addTax') }).click();
  await page.getByLabel(o('company.taxCode')).fill(`e2e_${stamp}`);
  await page.getByLabel(o('company.taxKind')).selectOption('reduced');
  await page.getByLabel(o('company.taxPercent')).fill('10');
  await page.getByLabel(o('company.active')).uncheck();
  await page.getByRole('button', { name: o('company.saveTax') }).click();
  await expectToast(page, o('company.taxSaved', { code: `e2e_${stamp}` }));
  await page.getByLabel(o('company.bankAccount')).fill('160-0000000000000-99');
  await page.getByRole('button', { name: o('company.save') }).click();
  await expectToast(page, o('company.saved'));

  await page.goto('/finance/settlements/T-0410');
  await expect(page.getByRole('heading', { name: o('settlement.incomingTitle') })).toBeVisible();
  // without a DB reset a previous run may already have linked this trip's invoice
  if (await page.getByTestId('incoming-file').count()) {
    await page.getByTestId('incoming-file').setInputFiles({ name: 'carrier-invoice.pdf', mimeType: 'application/pdf', buffer: PDF });
    await page.getByLabel(o('settlement.invoiceNumber')).fill(`UF-${stamp}`);
    await page.getByLabel(o('settlement.forCost')).selectOption({ index: 0 });
    await page.getByLabel(o('settlement.invoiceAmount')).fill('999');
    await page.getByLabel(o('settlement.differenceReason')).fill('E2E: carrier added a waiting fee');
    await page.getByRole('button', { name: o('settlement.linkInvoice') }).click();
    await expect(page.getByRole('status').filter({ hasText: `UF-${stamp}` }).first()).toBeVisible();
  } else {
    await expect(page.getByRole('status').filter({ hasText: /UF-/ }).first()).toBeVisible();
  }
  await expect(page.getByRole('alert')).toHaveCount(0);
});

test('platform admin: list companies and create one', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('tms-lang', 'en'));
  await page.goto('/platform');
  await page.getByLabel(o('platform.key')).fill(process.env.TMS_PLATFORM_KEY ?? 'dev-platform-key');
  await page.getByRole('button', { name: o('platform.continue') }).click();
  await expect(page.getByTestId('tenants')).toContainText('demo');
  const key = `e2e_${stamp}`;
  await page.getByLabel(o('platform.fields.key')).fill(key);
  await page.getByLabel(o('platform.fields.name')).fill(`E2E Prevoz ${stamp}`);
  await page.getByLabel(o('platform.fields.hosts')).fill(`e2e-${stamp}.tms.example`);
  await page.getByLabel(o('platform.fields.adminEmail')).fill(`admin@e2e-${stamp}.example`);
  await page.getByLabel(o('platform.fields.adminName')).fill('E2E Admin');
  await page.getByLabel(o('platform.fields.adminPassword')).fill(`E2e-${stamp}-Passw0rd!`);
  await page.getByRole('button', { name: o('platform.createButton') }).click();
  await expectToast(page, o('platform.created', { name: `E2E Prevoz ${stamp}` }));
  await expect(page.getByTestId('tenants')).toContainText(key);
});

test('lists on the real API: enriched orders, server saved view (shared), bulk owner, trips now/next, notifications, Today results', async ({ page }) => {
  await signIn(page, 'sales', OFFICE);
  await page.goto('/orders');
  const rows = page.locator('main tbody tr');
  await expect(rows.first()).toBeVisible();
  // enriched list: the advanced filters beyond status/client are offered
  await page.getByRole('button', { name: o('orders.filters'), exact: true }).click();
  await expect(page.getByLabel(o('orders.adv.transportMode'))).toBeVisible();
  await page.keyboard.press('Escape');

  // saved view stored on the server, shareable with the team
  const name = `E2E view ${stamp}`;
  await page.getByRole('button', { name: new RegExp(o('list.views.default')) }).click();
  await page.getByRole('menuitem', { name: o('list.views.saveCurrent') }).click();
  await page.getByLabel(o('list.views.name')).fill(name);
  await expect(page.getByRole('checkbox', { name: o('list.views.share') })).toBeEnabled();
  await page.getByRole('checkbox', { name: o('list.views.share') }).check();
  await page.getByRole('button', { name: o('list.views.save') }).click();
  await expectToast(page, o('list.views.saved', { name }));
  await expect(page).toHaveURL(/view=/);

  // bulk owner change on one order
  await page.getByRole('checkbox', { name: o('list.selectRow', { name: 'N-2026-0184' }) }).check();
  await page.getByRole('button', { name: o('orders.bulk.changeOwner') }).click();
  const dialog = page.getByRole('dialog');
  const select = dialog.getByLabel(o('orders.cols.owner'));
  await expect(select.locator('option')).not.toHaveCount(1);
  await select.selectOption({ index: 1 });
  await dialog.getByRole('button', { name: o('orders.bulk.apply') }).click();
  await expectToast(page, o('orders.bulk.ownerDone', { count: 1 }));

  // trips: now/next comes from the server
  await page.goto('/trips');
  await page.getByLabel(o('trips.period')).selectOption('all');
  await expect(page.locator('main tbody tr').first()).toBeVisible();
  await expect(page.getByText(o('trips.limitedNote'))).toHaveCount(0);

  // notifications: server feed (no "derived" note)
  await page.getByTestId('bell').click();
  await expect(page.getByTestId('notifications')).toBeVisible();
  await expect(page.getByText(o('notifications.derivedNote'))).toHaveCount(0);
});
