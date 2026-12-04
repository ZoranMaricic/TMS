import { expect, test } from '@playwright/test';
import { COMBOS, seedPrefs, shot, t as tt } from './helpers';

const T = (lang: 'sr-Latn' | 'en') => {
  const d = (key: string, params?: Record<string, string | number>) => tt('driver', lang, key, params);
  const pod = d('docTypes.POD');
  return {
    trips: d('trips.title'),
    review: d('trips.reviewPlan'),
    ack: d('trip.acknowledge'),
    next: d('trips.openNextStop'),
    arrive: d('events.arrived.action'),
    doc: d('stop.document'),
    send: d('doc.send', { type: pod }),
    received: d('doc.received', { type: pod }),
  };
};
const sd = (key: string) => tt('driver', 'sr-Latn', key);

// 1×1 JPEG
const JPEG = Buffer.from(
  '/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAP//////////////////////////////////////////////////////////////////////////////////////wgALCAABAAEBAREA/8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQABPxA=',
  'base64',
);

for (const combo of COMBOS) {
  test(`driver flow · ${combo.lang} · ${combo.theme}`, async ({ page }) => {
    const t = T(combo.lang);
    const errors: string[] = [];
    page.on('pageerror', (e) => errors.push(e.message));
    await seedPrefs(page, combo);
    const out = (name: string) => shot('driver', name, combo);

    await page.goto('/');
    await expect(page.getByRole('heading', { level: 1, name: t.trips })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', combo.lang);
    if (combo.theme === 'dark') await expect(page.locator('html')).toHaveClass(/dark/);
    await expect(page.getByText(/EUR|€/)).toHaveCount(0); // never prices
    await page.screenshot({ path: out('05-my-trips') });

    await page.getByRole('link', { name: t.review }).click();
    await page.screenshot({ path: out('05b-trip') });
    await page.getByRole('button', { name: t.ack }).click();
    await page.getByRole('link', { name: t.next }).click();
    const action = page.getByTestId('stop-action');
    await expect(action).toHaveText(t.arrive);
    // 48×48 minimum targets for the primary actions
    const box = await action.boundingBox();
    expect(box!.height).toBeGreaterThanOrEqual(48);
    await page.screenshot({ path: out('06-stop') });

    await page.getByRole('link', { name: new RegExp(`^${t.doc}`) }).click();
    await page.getByTestId('camera-input').setInputFiles({ name: 'pod.jpg', mimeType: 'image/jpeg', buffer: JPEG });
    await expect(page.getByTestId('send-document')).toHaveText(t.send);
    await page.screenshot({ path: out('07-document') });
    await page.getByTestId('send-document').click();
    await expect(page.getByRole('status').filter({ hasText: t.received })).toBeVisible();
    expect(errors).toEqual([]);
  });
}

test('offline: banner, write actions disabled with an explanation', async ({ page, context }) => {
  await seedPrefs(page, { lang: 'sr-Latn', theme: 'light' });
  await page.goto('/stops/st-3');
  await expect(page.getByTestId('stop-action')).toBeVisible();
  await context.setOffline(true);
  await expect(page.getByTestId('offline-banner')).toHaveText(sd('offline.banner'));
  await expect(page.getByTestId('stop-action')).toHaveAttribute('aria-disabled', 'true');
  await expect(page.getByTestId('stop-action')).toHaveAccessibleDescription(sd('offline.actionsDisabled'));
  await page.screenshot({ path: 'screenshots/driver/06-stop-offline--sr-Latn--light.png' });
  await context.setOffline(false);
  await expect(page.getByTestId('offline-banner')).toHaveCount(0);
});
