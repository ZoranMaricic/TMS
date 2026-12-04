import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { tr } from '../test/tr';
import { api, signIn } from './session';

const OFFICE = 'http://localhost:5283';
const DRIVER = 'http://localhost:5284';
const load = (p: string) => JSON.parse(readFileSync(new URL(`../${p}`, import.meta.url), 'utf8')) as object;
const office = load('apps/office/src/locales/en.json');
const common = load('packages/ui/src/i18n/locales/en.json');
const driver = load('apps/driver/src/locales/en.json');
const o = (k: string, p?: Record<string, string | number>) => tr(office, 'en', k, p);
const c = (k: string, p?: Record<string, string | number>) => tr(common, 'en', k, p);
const d = (k: string, p?: Record<string, string | number>) => tr(driver, 'en', k, p);

const CLIENT_ALFA = '01937a00-0000-7000-8000-000000000201';
// 1×1 JPEG
const JPEG = Buffer.from('/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAP//////////////////////////////////////////////////////////////////////////////////////wgALCAABAAEBAREA/8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQABPxA=', 'base64');

test.describe.configure({ mode: 'serial' });

/** Asserts a toast (the polite live region at the bottom right). */
async function expectToast(page: Page, text: string | RegExp) {
  await expect(page.locator('div.fixed[role="status"]').getByText(text).first()).toBeVisible();
}

async function fillDateTime(page: Page, label: RegExp | string, index: number, value: string) {
  await page.getByRole('group', { name: label }).locator('input[type="datetime-local"]').nth(index).fill(value);
}

test('sales: quote sent → accepted → order created → handed over', async ({ page }) => {
  await signIn(page, 'sales', OFFICE);
  const inquiry = await api<{ id: string; number: string }>(page, OFFICE, 'POST', '/api/inquiries', {
    clientId: CLIENT_ALFA,
    receivedAt: new Date().toISOString(),
    origin: { name: null, address: 'Autoput 1', city: 'Beograd', country: 'RS' },
    destination: { name: null, address: 'Futoška 5', city: 'Novi Sad', country: 'RS' },
    cargoDescription: 'E2E pallets',
    pallets: 10,
    massKg: 5000,
    loadingFrom: '2026-12-04T07:00:00Z',
    loadingTo: '2026-12-04T09:00:00Z',
    unloadingBy: '2026-12-04T15:00:00Z',
    specialRequirements: null,
    clientNote: null,
    status: null,
    version: null,
  });
  await api(page, OFFICE, 'POST', '/api/quotes', {
    inquiryId: inquiry.id,
    clientId: CLIENT_ALFA,
    currency: 'EUR',
    validUntil: '2026-12-20',
    advancePercent: null,
    note: null,
    lines: [{ description: 'Transport Beograd → Novi Sad', quantity: 10, unit: 'pallet', amount: '800.00' }],
  });

  await page.goto(`/sales/inquiries/${inquiry.number}`);
  await page.getByRole('button', { name: o('inquiry.sendVersion') }).click();
  await expectToast(page, o('inquiry.sent', { version: 1 }));
  await page.getByRole('button', { name: o('inquiry.acceptVersion') }).click();
  await expectToast(page, o('inquiry.accepted', { version: 1 }));
  await page.getByRole('button', { name: o('inquiry.createOrder', { version: 1 }) }).click();
  await expect(page).toHaveURL(/\/sales\/orders\/N-[\d-]+\/draft$/);
  const orderNumber = page.url().match(/(N-[\d-]+)\/draft/)![1]!;

  // complete what handover needs; empty fields mean unknown
  await page.getByLabel(o('draft.fields.team'), { exact: true }).fill('Dispečing Beograd');
  await page.getByLabel(o('draft.fields.loadingPlace'), { exact: true }).fill('Beograd, Autoput 1');
  await page.getByLabel(o('draft.fields.unloadingPlace'), { exact: true }).fill('Novi Sad, Futoška 5');
  await page.getByLabel(o('draft.fields.pallets'), { exact: true }).fill('10');
  await page.getByLabel(o('draft.fields.weightKg'), { exact: true }).fill('5000');
  await fillDateTime(page, o('draft.fields.loadingWindow'), 0, '2026-12-04T08:00');
  await fillDateTime(page, o('draft.fields.loadingWindow'), 1, '2026-12-04T10:00');
  await fillDateTime(page, o('draft.fields.unloadingWindow'), 0, '2026-12-04T13:00');
  await fillDateTime(page, o('draft.fields.unloadingWindow'), 1, '2026-12-04T16:00');
  await page.getByRole('button', { name: o('draft.saveDraft') }).click();
  await expectToast(page, o('draft.saved'));
  await page.getByRole('button', { name: o('draft.handover') }).click();
  await expect(page).toHaveURL(new RegExp(`/orders/${orderNumber}$`));
  await expect(page.locator('main h1')).toHaveText(orderNumber);
});

test('dispatch: conflict → split lot, move lot, swap vehicle → plan confirmed', async ({ page }) => {
  await signIn(page, 'dispatcher', OFFICE);
  await page.goto('/dispatch');
  await expect(page.getByTestId('trip-T-0415')).toBeVisible();

  // conflict path: the server rejects and keeps the draft
  await page.getByTestId('confirm-plan').click();
  await expect(page.getByText(o('dispatch.confirm.rejectedTitle'))).toBeVisible();
  await expect(page.getByTestId('trip-T-0415')).toBeVisible();

  // split N-2026-0191 (4 pallets) into 3 + 1
  const lot0191 = page.locator('article', { hasText: 'N-2026-0191' }).first();
  await lot0191.getByRole('button', { name: o('dispatch.lot.split') }).click();
  await page.getByLabel(o('dispatch.lot.splitPallets')).fill('1');
  await page.getByRole('button', { name: o('dispatch.lot.splitSubmit') }).click();
  await expectToast(page, o('dispatch.toast.split', { order: 'N-2026-0191' }));

  // move N-2026-0190 (unknown weight, causes the overload) to a new trip
  const lot0190 = page.locator('article', { hasText: 'N-2026-0190' }).first();
  await lot0190.getByRole('button', { name: o('dispatch.lot.assignAria', { order: 'N-2026-0190' }) }).click();
  await page.getByRole('menuitem', { name: o('dispatch.lot.newTrip') }).click();
  await expectToast(page, o('dispatch.toast.assigned'));

  // swap the vehicle that is in service
  const trip = page.getByTestId('trip-T-0415');
  await trip.getByRole('button', { name: new RegExp(o('dispatch.vehicle.replace')) }).click();
  await page.getByRole('menuitem', { name: /NS-456-BB/ }).click();
  await expectToast(page, o('dispatch.toast.vehicleReplaced'));
  await expect(trip.getByRole('alert')).toHaveCount(0);

  // success path
  await trip.click({ position: { x: 10, y: 10 } });
  await page.keyboard.press('p');
  await expectToast(page, /Plan confirmed · T-0415 · version \d+/);
  await expect(page.getByTestId('trip-T-0415')).toContainText(o('dispatch.trip.confirmed'));
});

test('driver: acknowledge plan, arrived / work done / departed, POD upload retried with the same Idempotency-Key', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await signIn(page, 'driver', DRIVER);
  await page.goto(`${DRIVER}/`);
  await expect(page.getByRole('heading', { level: 1, name: d('trips.title') })).toBeVisible();

  // trip with a changed plan → review and confirm
  await page.getByRole('link', { name: /T-0409/ }).first().click();
  const ack = page.getByRole('button', { name: d('trip.acknowledge') });
  if (await ack.isVisible()) {
    await ack.click();
    await expectToast(page, /Review confirmed · version \d+/);
  }
  await page.locator('main ol a').first().click();
  const action = page.getByTestId('stop-action');
  for (const step of [d('events.arrived.action'), /Report (loading|unloading) done/, d('events.departed.action')]) {
    await expect(action).toHaveText(step);
    await action.click();
    await expect(action).not.toHaveText(step);
  }

  // POD for N-2026-0179 on the completed trip T-0398; the first upload fails on the network
  await page.goto(`${DRIVER}/`);
  await page.getByRole('link', { name: /T-0398/ }).click();
  await page.locator('main ol a').last().click();
  await page.getByRole('link', { name: new RegExp(`^${d('stop.document')}`) }).click();
  await page.getByRole('button', { name: d('docTypes.POD'), exact: true }).click();
  await page.getByTestId('camera-input').setInputFiles({ name: 'pod.jpg', mimeType: 'image/jpeg', buffer: JPEG });
  const keys: string[] = [];
  let failed = false;
  await page.route('**/api/driver/trips/*/documents', async (route) => {
    keys.push(route.request().headers()['idempotency-key'] ?? '');
    if (!failed) {
      failed = true;
      return route.abort('internetdisconnected');
    }
    return route.continue();
  });
  const send = page.getByTestId('send-document');
  await send.click();
  await expect(page.getByText(d('send.notSentInline'))).toBeVisible();
  await send.click();
  await expect(page.getByRole('status').filter({ hasText: d('doc.received', { type: d('docTypes.POD') }) })).toBeVisible();
  expect(keys).toHaveLength(2);
  expect(keys[0]).toBeTruthy();
  expect(keys[1]).toBe(keys[0]);
});

test('finance: record cost, accept POD, issue final invoice, record + apply payment', async ({ page }) => {
  await signIn(page, 'accountant', OFFICE);

  await page.goto('/finance/settlements/T-0410');
  await page.getByText(o('settlement.addCost')).click();
  await page.getByLabel(o('settlement.cols.cost'), { exact: true }).fill('E2E toll');
  await page.getByLabel(/Cost amount/).fill('35');
  await page.getByRole('button', { name: o('settlement.saveCost') }).click();
  await expectToast(page, o('settlement.costAdded'));
  await expect(page.getByRole('cell', { name: 'E2E toll' })).toBeVisible();

  await page.goto('/orders/N-2026-0179?tab=documents');
  await page.getByRole('button', { name: o('order.documents.accept', { kind: 'POD' }) }).click();
  await expectToast(page, o('order.documents.acceptedToast', { kind: 'POD' }));

  await page.goto('/finance/invoices/draft/N-2026-0179');
  await expect(page.getByText(o('precondition.documents.ok'))).toBeVisible();
  await page.getByRole('button', { name: o('invoiceDraft.issue') }).click();
  await expect(page).toHaveURL(/\/finance\/invoices\/F-2026-\d+$/);

  await page.getByRole('button', { name: o('invoice.recordPayment') }).click();
  await expectToast(page, o('invoice.paymentRecorded'));
  await page.getByRole('button', { name: o('invoice.apply') }).click();
  await expect(page.getByText(/is closed/)).toBeVisible();
  await expect(page.getByRole('alert')).toHaveCount(0);
  void c;
});
