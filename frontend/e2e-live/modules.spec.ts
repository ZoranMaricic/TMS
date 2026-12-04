import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { tr } from '../test/tr';
import { signIn, type USERS } from './session';

/**
 * One live flow per office module from the 2026-12-04 design update. Each test first probes its route and
 * skips (with the reason) while the backend doesn't serve it yet, so the suite stays green during the rollout.
 */
const OFFICE = 'http://localhost:5283';
const load = (p: string) => JSON.parse(readFileSync(new URL(`../${p}`, import.meta.url), 'utf8')) as object;
const office = load('apps/office/src/locales/en.json');
const o = (k: string, p?: Record<string, string | number>) => tr(office, 'en', k, p);
const stamp = Date.now().toString(36).slice(-5).toUpperCase();

test.describe.configure({ mode: 'serial' });

async function open(page: Page, user: keyof typeof USERS, probe: string, path: string) {
  await signIn(page, user, OFFICE);
  const res = await page.request.get(`${OFFICE}${probe}`);
  test.skip([404, 405, 501].includes(res.status()), `backend does not serve ${probe} yet (${res.status()})`);
  expect(res.ok(), `${probe} → ${res.status()}`).toBeTruthy();
  await page.goto(path);
  await expect(page.locator('main h1').first()).toBeVisible();
  await expect(page.locator('main .animate-pulse')).toHaveCount(0);
}

test('code lists: add an item to Packaging, then deactivate it', async ({ page }) => {
  await open(page, 'manager', '/api/code-lists', '/code-lists?list=packaging');
  const code = `E2E${stamp}`;
  await page.getByRole('button', { name: o('codeLists.add') }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel(o('codeLists.cols.code')).fill(code);
  await dialog.getByLabel(o('codeLists.cols.name')).fill(`E2E pallet ${stamp}`);
  await dialog.getByRole('button', { name: o('codeLists.form.save') }).click();
  await expect(dialog).toBeHidden();
  const row = page.getByTestId('code-row').filter({ hasText: code });
  await expect(row).toBeVisible();
  await row.getByRole('switch').click();
  await expect(row.getByRole('switch')).toHaveAttribute('aria-checked', 'false');
});

test('partner network: open a carrier and request its documents', async ({ page }) => {
  await open(page, 'manager', '/api/partners', '/partners');
  await page.getByTestId('carrier-row').first().getByRole('button').first().click();
  const drawer = page.getByTestId('carrier-drawer');
  await expect(drawer.getByRole('heading', { name: o('partners.drawer.documents') })).toBeVisible();
  await expect(drawer).toContainText(o('partners.rating.validDocuments'));
  await drawer.getByRole('button', { name: o('partners.actions.requestDocs') }).click();
  const dialog = page.getByRole('dialog', { name: o('partners.docsDialog.title') });
  const boxes = dialog.getByRole('checkbox');
  if (!(await boxes.first().isChecked())) await boxes.first().check();
  await dialog.getByRole('button', { name: o('partners.docsDialog.send') }).click();
  await expect(dialog).toBeHidden();
});

test('banks: match the first suggested statement line', async ({ page }) => {
  await open(page, 'accountant', '/api/finance/bank-accounts', '/finance/banks');
  const rows = page.getByTestId('bank-row');
  await expect(rows.first()).toBeVisible();
  const before = await rows.count();
  const match = page.getByRole('button', { name: /^Match .+ with / }).first();
  test.skip((await match.count()) === 0, 'no open statement line with a suggestion in the seed');
  await match.click();
  await expect(rows).toHaveCount(before - 1);
});

test('payroll: open the latest month and export it for accounting', async ({ page }) => {
  await open(page, 'accountant', '/api/finance/payroll/runs', '/finance/payroll');
  await expect(page.getByTestId('payroll-row').first()).toBeVisible();
  // the seed leaves the per diem and the EUR rate unconfirmed, which blocks approval
  await expect(page.getByTestId('payroll-rates')).toBeVisible();
  await expect(page.getByTestId('payroll-blocked')).toBeVisible();
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: o('payroll.export') }).click();
  expect((await download).suggestedFilename()).toMatch(/\.csv$/);
});

test('VAT refund: open a draft, then create a claim and add receipts from fuel cards', async ({ page }) => {
  await open(page, 'accountant', '/api/finance/vat-refunds', '/finance/vat-refunds');
  await page.getByRole('button', { name: 'PV-26-HU2' }).click();
  await expect(page.getByTestId('vat-drawer')).toContainText(o('vatRefund.issueTitle'));
  await page.keyboard.press('Escape');
  await page.getByRole('button', { name: o('vatRefund.new') }).click();
  const dialog = page.getByRole('dialog');
  // pick a country without a claim yet, so a repeat run (without a demo reset) doesn't hit vat_refund_overlaps
  const claimed = new Set(((await (await page.request.get(`${OFFICE}/api/finance/vat-refunds`)).json()) as { country: string }[]).map((x) => x.country));
  const options = await dialog.getByLabel(o('vatRefund.form.country')).locator('option').evaluateAll((els) => els.map((e) => (e as HTMLOptionElement).value));
  const country = options.find((c) => c && !claimed.has(c));
  test.skip(!country, 'every country in the list already has a claim; reset the demo to rerun');
  await dialog.getByLabel(o('vatRefund.form.country')).selectOption(country!);
  await dialog.getByRole('button', { name: o('vatRefund.form.save') }).click();
  const drawer = page.getByTestId('vat-drawer');
  await expect(drawer).toBeVisible();
  await drawer.getByRole('button', { name: o('vatRefund.addFromCards') }).click();
  await expect(page.locator('div.fixed[role="status"]').first()).toBeVisible();
});

test('excise refund: open the current quarter and download the specification', async ({ page }) => {
  await open(page, 'accountant', '/api/finance/excise-refunds', '/finance/excise');
  await expect(page.getByTestId('excise-checks')).toBeVisible();
  await expect(page.getByTestId('excise-checks')).toContainText(o('excise.check.receiptsWithPlate'));
  await expect(page.getByTestId('excise-not-ended')).toBeVisible();
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: o('excise.exportCsv') }).click();
  expect((await download).suggestedFilename()).toMatch(/\.csv$/);
});

const kpiValue = (page: Page, label: string) => page.getByTestId('module-kpis').getByRole('listitem').filter({ hasText: label }).locator('span').nth(1);

test('banks and VAT refund: the KPI strips show the server counts', async ({ page }) => {
  await open(page, 'accountant', '/api/finance/bank-transactions/kpis', '/finance/banks');
  const bank = (await (await page.request.get(`${OFFICE}/api/finance/bank-transactions/kpis`)).json()) as { open: number; withSuggestion: number };
  await expect(kpiValue(page, o('banks.kpi.open'))).toHaveText(String(bank.open));
  await expect(kpiValue(page, o('banks.kpi.suggested'))).toHaveText(String(bank.withSuggestion));
  const vatRes = await page.request.get(`${OFFICE}/api/finance/vat-refunds/kpis`);
  test.skip([404, 405, 501].includes(vatRes.status()), 'backend does not serve the VAT KPIs yet');
  const vat = (await vatRes.json()) as { availableReceipts: number };
  await page.goto('/finance/vat-refunds');
  await expect(kpiValue(page, o('vatRefund.kpi.available'))).toHaveText(String(vat.availableReceipts));
});

test('partner network: save a carrier edit, offer a trip and record the decline', async ({ page }) => {
  await open(page, 'manager', '/api/partners', '/partners');
  await page.getByTestId('carrier-row').filter({ hasText: o('partners.status.active') }).first().getByRole('button').first().click();
  const drawer = page.getByTestId('carrier-drawer');
  const name = (await drawer.getByRole('heading').first().innerText()).trim();
  await drawer.getByRole('button', { name: o('partners.actions.edit') }).click();
  const edit = page.getByRole('dialog', { name: o('partners.editDialog.title', { name }) });
  await edit.getByLabel(o('partners.drawer.phone')).fill(`+381 11 ${stamp}`);
  await edit.getByRole('button', { name: o('partners.editDialog.save') }).click();
  await expect(edit).toBeHidden();
  await expect(drawer).toContainText(`+381 11 ${stamp}`);

  await drawer.getByRole('button', { name: o('partners.actions.offerTrip') }).click();
  const offerDialog = page.getByRole('dialog', { name: o('partners.offerDialog.title', { name }) });
  const trips = offerDialog.getByLabel(o('partners.offerDialog.trip')).locator('option:not([value=""])');
  await expect(trips.first().or(offerDialog.getByText(o('partners.offerDialog.noTrips')))).toBeAttached();
  test.skip((await trips.count()) === 0, 'no subcontracted trip waits for a carrier in the seed');
  const tripLabel = (await trips.first().innerText()).trim();
  await offerDialog.getByLabel(o('partners.offerDialog.trip')).selectOption({ index: 1 });
  await offerDialog.getByLabel(o('partners.offerDialog.price')).fill('900');
  await offerDialog.getByRole('button', { name: o('partners.offerDialog.send') }).click();
  await expect(offerDialog).toBeHidden();
  const offer = drawer.getByTestId('carrier-offer').filter({ has: page.getByRole('button', { name: /^Record that the carrier declined trip / }) }).first();
  await expect(offer, `offer for ${tripLabel}`).toBeVisible();
  await offer.getByRole('button', { name: /^Record that the carrier declined trip / }).click();
  const decline = page.getByRole('dialog', { name: /^Carrier declined trip / });
  await decline.getByLabel(o('partners.offer.reason')).fill(`E2E ${stamp}`);
  await decline.getByRole('button', { name: o('partners.offer.decline') }).click();
  await expect(decline).toBeHidden();
  await expect(drawer).toContainText(`E2E ${stamp}`);
});

test('VAT refund: import a fuel card CSV, then the same file again is skipped as duplicate', async ({ page }) => {
  await open(page, 'accountant', '/api/finance/vat-refunds', '/finance/vat-refunds');
  const csv = ['date,provider,country,description,category,vehicle,liters,gross,vat,vatRate,currency,plateOnReceipt', `2026-09-15,DKV,AT,E2E Graz ${stamp},fuel,NS-042-AT,120,198.40,,20,EUR,true`].join('\n');
  const upload = async () => {
    await page.getByRole('button', { name: o('vatRefund.importCards') }).click();
    const dialog = page.getByRole('dialog', { name: o('vatRefund.cardImport.title') });
    await dialog.getByLabel(o('vatRefund.cardImport.file')).setInputFiles({ name: 'kartice.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await dialog.getByRole('button', { name: o('vatRefund.cardImport.submit') }).click();
    return dialog;
  };
  let dialog = await upload();
  await expect(dialog.getByTestId('card-import-result')).toContainText(o('vatRefund.cardImport.result', { imported: 1, skipped: 0 }));
  await dialog.getByRole('button', { name: o('vatRefund.cardImport.done') }).click();
  dialog = await upload();
  await expect(dialog.getByTestId('card-import-result')).toContainText(o('vatRefund.cardImport.result', { imported: 0, skipped: 1 }));
});
