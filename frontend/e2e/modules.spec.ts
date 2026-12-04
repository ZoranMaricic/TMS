import { expect, test, type Page } from '@playwright/test';
import { COMBOS, seedPrefs, shot, t as tt } from './helpers';

/** The six modules from the 2026-12-04 design update: partner network, code lists, banks, payroll, VAT refund, excise refund. */
const eo = (key: string, params?: Record<string, string | number>) => tt('office', 'en', key, params);
const ec = (key: string, params?: Record<string, string | number>) => tt('common', 'en', key, params);

const MODULE_SCREENS = [
  { name: '19-partners', path: '/partners' },
  { name: '19b-partner-detail', path: '/partners?carrier=c-07', drawer: 'carrier-drawer' },
  { name: '20-code-lists', path: '/code-lists' },
  { name: '21-banks', path: '/finance/banks' },
  { name: '21b-bank-line', path: '/finance/banks?tx=bt-2', drawer: 'bank-drawer' },
  { name: '22-payroll', path: '/finance/payroll' },
  { name: '23-vat-refunds', path: '/finance/vat-refunds' },
  { name: '23b-vat-refund-detail', path: '/finance/vat-refunds?refund=PV-26-HU2', drawer: 'vat-drawer' },
  { name: '24-excise', path: '/finance/excise' },
];

/** The value cell of a KPI tile, found by its label. */
const kpiValue = (page: Page, label: string) => page.getByTestId('module-kpis').getByRole('listitem').filter({ hasText: label }).locator('span').nth(1);

async function settled(page: Page) {
  await expect(page.locator('main h1').first()).toBeVisible();
  await expect(page.locator('.animate-pulse')).toHaveCount(0);
}

for (const combo of COMBOS) {
  test(`module screens render · ${combo.lang} · ${combo.theme}`, async ({ page }) => {
    const errors: string[] = [];
    page.on('pageerror', (e) => errors.push(e.message));
    await seedPrefs(page, combo);
    await page.goto('/');
    const nav = page.getByRole('navigation', { name: tt('office', combo.lang, 'nav.label') });
    for (const key of ['carriers', 'banks', 'payroll', 'vatRefunds', 'excise']) await expect(nav.getByRole('link', { name: tt('office', combo.lang, `nav.${key}`) })).toBeVisible();
    await expect(page.getByRole('link', { name: tt('office', combo.lang, 'nav.codeLists') })).toBeVisible();
    for (const s of MODULE_SCREENS) {
      await page.goto(s.path);
      await settled(page);
      if (s.drawer) await expect(page.getByTestId(s.drawer)).toBeVisible();
      await page.screenshot({ path: shot('office', s.name, combo), fullPage: !s.drawer });
    }
    expect(errors).toEqual([]);
  });
}

test.describe('modules (en, light)', () => {
  test.beforeEach(async ({ page }) => seedPrefs(page, { lang: 'en', theme: 'light' }));

  test('partner network: filter, search, approve a waiting carrier, block needs a reason, invite', async ({ page }) => {
    await page.goto('/partners');
    const rows = page.getByTestId('carrier-row');
    await expect(rows).toHaveCount(9);
    await page.getByRole('button', { name: new RegExp(`^${eo('partners.filters.pending')}`) }).click();
    await expect(rows).toHaveCount(2);
    await page.getByRole('button', { name: new RegExp(`^${eo('partners.filters.all')}`) }).click();
    await page.getByLabel(eo('partners.searchLabel')).fill('drina');
    await expect(rows).toHaveCount(1);
    await page.getByLabel(eo('partners.searchLabel')).fill('');

    await page.getByRole('button', { name: 'Sava Trans Logistik d.o.o.' }).click();
    const drawer = page.getByTestId('carrier-drawer');
    await expect(drawer).toContainText('Nedostaje ATP sertifikat.');
    await drawer.getByRole('button', { name: eo('partners.actions.approve') }).click();
    await expect(page.getByText(eo('partners.toast.approve', { name: 'Sava Trans Logistik d.o.o.' }))).toBeVisible();
    await expect(drawer.getByRole('button', { name: eo('partners.actions.offerTrip') })).toBeVisible();

    await drawer.getByRole('button', { name: eo('partners.actions.block') }).click();
    const reason = page.getByRole('dialog', { name: eo('partners.reasonDialog.blockTitle', { name: 'Sava Trans Logistik d.o.o.' }) });
    await reason.getByRole('button', { name: eo('partners.actions.block') }).click();
    await expect(reason.getByText(eo('partners.reasonDialog.required'))).toBeVisible();
    await reason.getByLabel(eo('partners.reasonDialog.reason')).fill('CMR polisa nije obnovljena.');
    await reason.getByRole('button', { name: eo('partners.actions.block') }).click();
    await expect(page.getByText(eo('partners.toast.block', { name: 'Sava Trans Logistik d.o.o.' }))).toBeVisible();
    await expect(drawer).toContainText('CMR polisa nije obnovljena.');
    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();

    await page.getByRole('button', { name: eo('partners.invite') }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel(eo('partners.inviteDialog.email')).fill('not-an-email');
    await dialog.getByRole('button', { name: eo('partners.inviteDialog.send') }).click();
    await expect(dialog.getByText(eo('partners.inviteDialog.nameRequired'))).toBeVisible();
    await expect(dialog.getByText(eo('partners.inviteDialog.emailInvalid'))).toBeVisible();
    await dialog.getByLabel(eo('partners.inviteDialog.name')).fill('Novi Prevoznik d.o.o.');
    await dialog.getByLabel(eo('partners.inviteDialog.email')).fill('dispo@novi-prevoznik.example');
    await dialog.getByRole('button', { name: eo('partners.inviteDialog.send') }).click();
    await expect(page.getByText(eo('partners.inviteDialog.sent', { email: 'dispo@novi-prevoznik.example' }))).toBeVisible();
    await expect(drawer).toContainText('Novi Prevoznik d.o.o.');
  });

  test('partner network: edit a carrier, record a declined offer', async ({ page }) => {
    await page.goto('/partners?carrier=c-01');
    const drawer = page.getByTestId('carrier-drawer');
    await drawer.getByRole('button', { name: eo('partners.actions.edit') }).click();
    const edit = page.getByRole('dialog', { name: eo('partners.editDialog.title', { name: 'Petrović Trans d.o.o.' }) });
    await edit.getByLabel(eo('partners.drawer.email')).fill('not-an-email');
    await edit.getByLabel(eo('partners.editDialog.cmrValidTo')).fill('');
    await edit.getByLabel(eo('partners.editDialog.cmrNote')).fill('Polisa u obnovi.');
    await edit.getByRole('button', { name: eo('partners.editDialog.save') }).click();
    await expect(edit.getByText(eo('partners.inviteDialog.emailInvalid'))).toBeVisible();
    await expect(edit.getByText(eo('partners.editDialog.cmrDateRequired'))).toBeVisible();
    await edit.getByLabel(eo('partners.drawer.email')).fill('nalozi@petrovictrans.example');
    await edit.getByLabel(eo('partners.editDialog.cmrValidTo')).fill('2027-09-30');
    await edit.getByRole('button', { name: eo('partners.editDialog.save') }).click();
    await expect(page.getByText(eo('partners.toast.saved', { name: 'Petrović Trans d.o.o.' }))).toBeVisible();
    await expect(edit).toBeHidden();
    await expect(drawer).toContainText('nalozi@petrovictrans.example');

    const offer = drawer.getByTestId('carrier-offer');
    await expect(offer).toContainText('T-0421');
    await offer.getByRole('button', { name: eo('partners.offer.declineFor', { trip: 'T-0421' }) }).click();
    const decline = page.getByRole('dialog', { name: eo('partners.offer.declineTitle', { trip: 'T-0421' }) });
    await decline.getByLabel(eo('partners.offer.reason')).fill('Nema slobodno vozilo.');
    await decline.getByRole('button', { name: eo('partners.offer.decline') }).click();
    await expect(page.getByText(eo('partners.toast.offerDeclined', { trip: 'T-0421' }))).toBeVisible();
    await expect(offer).toContainText('Nema slobodno vozilo.');
    await expect(offer.getByRole('button')).toHaveCount(0);
  });

  test('code lists: switch list, duplicate code error, add item, deactivate', async ({ page }) => {
    await page.goto('/code-lists');
    await page.getByRole('button', { name: new RegExp(`^${eo('codeLists.lists.vehicleBodies')}`) }).click();
    await expect(page).toHaveURL(/list=vehicleBodies/);
    const rows = page.getByTestId('code-row');
    await expect(rows).toHaveCount(7);
    await page.getByRole('button', { name: eo('codeLists.add') }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', { name: eo('codeLists.form.save') }).click();
    await expect(dialog.getByText(eo('codeLists.form.codeRequired'))).toBeVisible();
    await dialog.getByLabel(eo('codeLists.cols.code')).fill('V01');
    await dialog.getByLabel(eo('codeLists.cols.name')).fill('Tegljač + kiper');
    await dialog.getByRole('button', { name: eo('codeLists.form.save') }).click();
    await expect(dialog.getByText(eo('codeLists.form.codeTaken', { code: 'V01' }))).toBeVisible();
    await dialog.getByLabel(eo('codeLists.cols.code')).fill('V08');
    await dialog.getByRole('button', { name: eo('codeLists.form.save') }).click();
    await expect(dialog).toBeHidden();
    await expect(rows).toHaveCount(8);
    const sw = page.getByRole('switch', { name: eo('codeLists.deactivate', { name: 'Tegljač + kiper' }) });
    await sw.click();
    await expect(page.getByRole('switch', { name: eo('codeLists.activate', { name: 'Tegljač + kiper' }) })).toHaveAttribute('aria-checked', 'false');
  });

  test('banks: match a suggested line, record a card statement as a cost', async ({ page }) => {
    await page.goto('/finance/banks');
    const rows = page.getByTestId('bank-row');
    await expect(rows).toHaveCount(5);
    const suggested = kpiValue(page, eo('banks.kpi.suggested'));
    const before = Number(await suggested.innerText());
    await page.getByRole('button', { name: eo('banks.matchAria', { counterparty: '[Klijent]', document: 'F-2026-0104' }) }).click();
    await expect(rows).toHaveCount(4);
    await expect(suggested).toHaveText(String(before - 1));
    await rows.filter({ hasText: 'NIS a.d.' }).getByRole('button').first().click();
    const drawer = page.getByTestId('bank-drawer');
    await expect(drawer).toContainText(eo('banks.drawer.noSuggestionCost'));
    await drawer.getByLabel(eo('banks.drawer.costDescription')).fill('Gorivo, novembar');
    await drawer.getByRole('button', { name: eo('banks.recordCost') }).click();
    await expect(drawer).toBeHidden();
    await expect(rows).toHaveCount(3);
  });

  test('payroll: warnings, approve, payment order, mark paid, export', async ({ page }) => {
    await page.goto('/finance/payroll');
    await expect(page.getByTestId('payroll-warnings')).toBeVisible();
    await expect(page.getByTestId('payroll-rates')).toBeVisible();
    await expect(page.getByTestId('payroll-row')).toHaveCount(6);
    await expect(page.getByRole('button', { name: eo('payroll.paymentOrder') })).toHaveCount(0);
    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: eo('payroll.export') }).click();
    expect((await download).suggestedFilename()).toBe('payroll-2026-11.csv');
    await expect(page.getByRole('button', { name: eo('payroll.approve') })).toHaveCount(0);
    await expect(page.getByTestId('payroll-blocked')).toBeVisible();
    await page.getByRole('button', { name: eo('payroll.confirmRates') }).click();
    await expect(page.getByTestId('payroll-rates')).toHaveCount(0);
    await page.getByRole('button', { name: eo('payroll.confirmDeductionFor', { driver: 'D. Popović' }) }).click();
    await page.getByRole('button', { name: eo('payroll.approve') }).click();
    await expect(page.locator('main h1 + *')).toHaveText(eo('payroll.state.approved'));
    const order = page.waitForEvent('download');
    await page.getByRole('button', { name: eo('payroll.paymentOrder') }).click();
    expect((await order).suggestedFilename()).toBe('payment-order-2026-11.csv');
    await page.getByRole('button', { name: eo('payroll.markPaid') }).click();
    await expect(page.getByText(eo('payroll.toast.paid', { month: 'November 2026' }))).toBeVisible();
    await expect(page.getByRole('button', { name: eo('payroll.markPaid') })).toHaveCount(0);
    await page.getByRole('button', { name: /October 2026/ }).click();
    await expect(page.getByTestId('payroll-warnings')).toHaveCount(0);
  });

  test('VAT refund: submit and decide a draft, create a claim and add card receipts, appeal a rejection', async ({ page }) => {
    await page.goto('/finance/vat-refunds');
    await expect(page.getByTestId('vat-row')).toHaveCount(5);
    await page.getByRole('button', { name: 'PV-26-HU2' }).click();
    const drawer = page.getByTestId('vat-drawer');
    await expect(drawer.locator('[aria-current="step"]')).toContainText(eo('vatRefund.steps.draft'));
    await drawer.getByRole('button', { name: eo('vatRefund.submit') }).click();
    await expect(page.getByText(eo('vatRefund.toast.submitted', { number: 'PV-26-HU2' }))).toBeVisible();
    await expect(drawer.locator('[aria-current="step"]')).toContainText(eo('vatRefund.steps.submitted'));
    await drawer.getByRole('button', { name: eo('vatRefund.recordDecision') }).click();
    const decision = page.getByRole('dialog', { name: eo('vatRefund.decision.title', { number: 'PV-26-HU2' }) });
    await decision.getByLabel(eo('vatRefund.decision.amount', { currency: 'EUR' })).fill('99999');
    await decision.getByRole('button', { name: eo('vatRefund.decision.save') }).click();
    await expect(decision.getByText(eo('vatRefund.decision.amountInvalid'))).toBeVisible();
    await decision.getByLabel(eo('vatRefund.decision.amount', { currency: 'EUR' })).fill('500');
    await decision.getByRole('button', { name: eo('vatRefund.decision.save') }).click();
    await expect(page.getByText(eo('vatRefund.toast.approved', { number: 'PV-26-HU2' }))).toBeVisible();
    await expect(drawer).toContainText(eo('vatRefund.approvedTitle'));
    await drawer.getByRole('button', { name: eo('vatRefund.markPaid') }).click();
    await expect(page.getByText(eo('vatRefund.toast.paid', { number: 'PV-26-HU2' }))).toBeVisible();
    await page.keyboard.press('Escape');

    await page.getByRole('button', { name: eo('vatRefund.new') }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel(eo('vatRefund.form.country')).selectOption('DE');
    await dialog.getByRole('button', { name: eo('vatRefund.form.save') }).click();
    await expect(drawer).toBeVisible();
    await expect(drawer).toContainText(eo('vatRefund.noReceipts'));
    await drawer.getByRole('button', { name: eo('vatRefund.submit') }).click();
    await expect(page.getByText(ec('errors.receipts_required'))).toBeVisible();
    await drawer.getByRole('button', { name: eo('vatRefund.addFromCards') }).click();
    await expect(drawer).toContainText(eo('vatRefund.receipts', { count: 2 }));
    await drawer.getByRole('button', { name: new RegExp(`^${eo('vatRefund.remove')}`) }).first().click();
    await expect(drawer).toContainText(eo('vatRefund.receipts', { count: 1 }));
    await page.keyboard.press('Escape');

    await page.getByRole('button', { name: 'PV-26-HU1' }).click();
    await drawer.getByRole('button', { name: eo('vatRefund.appeal') }).click();
    const appeal = page.getByRole('dialog', { name: eo('vatRefund.appealDialog.title', { number: 'PV-26-HU1' }) });
    await appeal.getByRole('button', { name: eo('vatRefund.appealDialog.send') }).click();
    await expect(appeal.getByText(eo('vatRefund.appealDialog.required'))).toBeVisible();
    await appeal.getByLabel(eo('vatRefund.appealDialog.note')).fill('Račun je izdat na ime firme, prilažemo kopiju.');
    await appeal.getByRole('button', { name: eo('vatRefund.appealDialog.send') }).click();
    await expect(page.getByText(eo('vatRefund.toast.appeal', { number: 'PV-26-HU1' }))).toBeVisible();
    await expect(drawer.locator('[aria-current="step"]')).toContainText(eo('vatRefund.steps.appeal'));
  });

  test('VAT refund: import a card CSV, see duplicates and bad rows, the KPI counts the new receipt', async ({ page }) => {
    await page.goto('/finance/vat-refunds');
    const available = kpiValue(page, eo('vatRefund.kpi.available'));
    await expect(available).toHaveText('3');
    await page.getByRole('button', { name: eo('vatRefund.importCards') }).click();
    const dialog = page.getByRole('dialog', { name: eo('vatRefund.cardImport.title') });
    const csv = [
      'date,provider,country,description,category,vehicle,liters,gross,vat,vatRate,currency,plateOnReceipt',
      '2026-08-10,DKV,AT,Gorivo · Graz,fuel,NS-042-AT,300,480.00,,20,EUR,true',
      'not-a-date,DKV,AT,X,fuel,NS-042-AT,1,10,,20,EUR,true',
    ].join('\n');
    await dialog.getByLabel(eo('vatRefund.cardImport.file')).setInputFiles({ name: 'kartice.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await dialog.getByRole('button', { name: eo('vatRefund.cardImport.submit') }).click();
    const result = dialog.getByTestId('card-import-result');
    await expect(result).toContainText(eo('vatRefund.cardImport.result', { imported: 1, skipped: 0 }));
    await expect(result).toContainText(eo('modmsg.csv_invalid_value', { row: 3, column: 'date' }));
    await dialog.getByRole('button', { name: eo('vatRefund.cardImport.done') }).click();
    await expect(available).toHaveText('4');

    await page.getByRole('button', { name: eo('vatRefund.importCards') }).click();
    await dialog.getByLabel(eo('vatRefund.cardImport.file')).setInputFiles({ name: 'kartice.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await dialog.getByRole('button', { name: eo('vatRefund.cardImport.submit') }).click();
    await expect(result).toContainText(eo('vatRefund.cardImport.result', { imported: 0, skipped: 1 }));
  });

  test('excise: current quarter waits for its end, confirm by hand, submit, record the decision, mark paid, download', async ({ page }) => {
    await page.goto('/finance/excise');
    await expect(page.getByTestId('excise-row')).toHaveCount(6);
    await expect(page.getByTestId('excise-not-ended')).toHaveText(eo('excise.notEnded'));
    await expect(page.getByRole('button', { name: eo('excise.submit') })).toHaveCount(0);
    await page.getByLabel(eo('excise.confirm.mileageRecords')).check();
    await page.getByRole('button', { name: eo('excise.confirmSave') }).click();
    await expect(page.getByText(eo('excise.toast.confirmed'))).toBeVisible();
    await page.getByRole('button', { name: eo('excise.confirmRate') }).click();
    await expect(page.getByTestId('excise-rate')).toHaveCount(0);
    await page.getByRole('button', { name: 'Q3 2026' }).click();
    await expect(page).toHaveURL(/quarter=2026-Q3/);
    await expect(page.getByTestId('excise-checks')).not.toContainText(eo('excise.checkMissing'));
    await page.getByRole('button', { name: eo('excise.submit') }).click();
    await expect(page.getByText(eo('excise.toast.submitted', { quarter: 'Q3 2026' }))).toBeVisible();
    await page.getByRole('button', { name: eo('excise.recordDecision') }).click();
    const decision = page.getByRole('dialog', { name: eo('excise.decision.title', { quarter: 'Q3 2026' }) });
    await decision.getByRole('button', { name: eo('excise.decision.save') }).click();
    await expect(page.getByText(eo('excise.toast.approved', { quarter: 'Q3 2026' }))).toBeVisible();
    await page.getByRole('button', { name: eo('excise.markPaid') }).click();
    await expect(page.getByText(eo('excise.toast.paid', { quarter: 'Q3 2026' }))).toBeVisible();
    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: eo('excise.exportCsv') }).click();
    expect((await download).suggestedFilename()).toBe('excise-2026-Q3.csv');
  });
});
