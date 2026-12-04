import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../../test/render';
import en from '../../locales/en.json';
import sr from '../../locales/sr-Latn.json';
import { BanksPage } from './BanksPage';
import { CarriersPage } from './CarriersPage';
import { CodeListsPage } from './CodeListsPage';
import { ExcisePage } from './ExcisePage';
import { PayrollPage } from './PayrollPage';
import { VatRefundsPage } from './VatRefundsPage';

const server = createMockServer();
beforeAll(() => server.listen());
beforeEach(() => resetDb());
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const render = (path: string, element: React.ReactNode, initialPath = path) =>
  renderWithProviders(null, { namespace: 'office', resources: { 'sr-Latn': sr, en }, routes: [{ path, element }], language: 'en', initialPath });
const bodyRows = (table: HTMLElement) => within(table).getAllByRole('row').filter((r) => r.closest('tbody'));

describe('module screens', () => {
  it('partner network: KPIs, status filter and the "not on the server yet" state', async () => {
    render('/partners', <CarriersPage />);
    const kpis = await screen.findByRole('list', { name: 'Partner network summary' });
    expect(within(kpis).getByText('of 9 carriers')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: /^Blocked/ }));
    await waitFor(() => expect(screen.getAllByTestId('carrier-row')).toHaveLength(1));
    expect(screen.getByTestId('carrier-row')).toHaveTextContent('Drina Express');
  });

  it('shows the module-missing empty state on 404', async () => {
    server.use(http.get('/api/partners', () => HttpResponse.json({ code: 'not_found' }, { status: 404 })));
    render('/partners', <CarriersPage />);
    expect(await screen.findByText('This module isn’t available on the server yet')).toBeInTheDocument();
  });

  it('code lists: client-side validation before the request', async () => {
    render('/code-lists', <CodeListsPage />);
    await screen.findAllByTestId('code-row');
    await userEvent.click(screen.getByRole('button', { name: 'New item' }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Add item' }));
    expect(within(dialog).getByText('Enter a code.')).toBeInTheDocument();
    expect(within(dialog).getByText('Enter a name.')).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Code')).toHaveAttribute('aria-invalid', 'true');
  });

  it('banks: account card filters statement lines', async () => {
    render('/finance/banks', <BanksPage />);
    await waitFor(() => expect(screen.getAllByTestId('bank-row')).toHaveLength(5));
    const eurCard = screen.getAllByRole('button', { pressed: false }).find((b) => b.textContent?.includes('EUR') && b.textContent.includes('Banca'));
    expect(eurCard).toBeDefined();
    await userEvent.click(eurCard!);
    await waitFor(() => expect(screen.getAllByTestId('bank-row')).toHaveLength(2));
  });

  it('payroll: totals row and warnings for a draft month', async () => {
    render('/finance/payroll', <PayrollPage />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Payroll for November 2026' })).toBeInTheDocument();
    expect(screen.getByTestId('payroll-warnings')).toHaveTextContent('T-0415, T-0416');
    const table = screen.getByRole('table');
    expect(bodyRows(table)).toHaveLength(6);
    expect(within(table).getByRole('rowheader', { name: 'Total' })).toBeInTheDocument();
  });

  it('VAT refund: open/closed filter', async () => {
    render('/finance/vat-refunds', <VatRefundsPage />);
    await waitFor(() => expect(screen.getAllByTestId('vat-row')).toHaveLength(5));
    await userEvent.click(screen.getByRole('button', { name: /^Closed/ }));
    await waitFor(() => expect(screen.getAllByTestId('vat-row')).toHaveLength(2));
  });

  it('excise: conditions show met and unmet with text, not colour alone', async () => {
    render('/finance/excise', <ExcisePage />);
    const checks = await screen.findByTestId('excise-checks');
    expect(within(checks).getAllByText('not met yet')).toHaveLength(3);
    expect(within(checks).getAllByText('met')).toHaveLength(1);
    expect(screen.getByText('2 receipts without a plate')).toBeInTheDocument();
  });

  it('excise: the current quarter explains why it cannot be submitted yet', async () => {
    render('/finance/excise', <ExcisePage />);
    await screen.findByTestId('excise-checks');
    expect(screen.queryByRole('button', { name: 'Submit claim' })).not.toBeInTheDocument();
    expect(screen.getByTestId('excise-not-ended')).toHaveTextContent('You can submit once the quarter has ended.');
  });

  it('excise: a refused submit names the unmet conditions', async () => {
    server.use(http.post('/api/finance/excise-refunds/2026/3/submit', () => HttpResponse.json({ code: 'excise_conditions_not_met', params: { failed: 'receiptsWithPlate,mileageRecords' } }, { status: 422 })));
    render('/finance/excise', <ExcisePage />, '/finance/excise?quarter=2026-Q3');
    await screen.findByTestId('excise-checks');
    await userEvent.click(await screen.findByRole('button', { name: 'Submit claim' }));
    expect(await screen.findByText(/Not met: Every receipt has a licence plate; Mileage records/)).toBeInTheDocument();
  });

  it('payroll: blocking warnings hide approval until the rates and the deduction are confirmed', async () => {
    render('/finance/payroll', <PayrollPage />);
    expect(await screen.findByTestId('payroll-blocked')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Approve payroll' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Confirm rates' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Confirm the deduction for D. Popović' }));
    expect(await screen.findByRole('button', { name: 'Approve payroll' })).toBeInTheDocument();
  });

  it('partner network: blocking needs a reason', async () => {
    render('/partners', <CarriersPage />);
    await userEvent.click((await screen.findAllByTestId('carrier-row'))[0]!.querySelector('button, a')!);
    await userEvent.click(await screen.findByRole('button', { name: 'Block' }));
    const dialog = await screen.findByRole('dialog', { name: /^Block / });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Block' }));
    expect(within(dialog).getByText('Enter the reason.')).toBeInTheDocument();
  });

  it('partner network: record that the carrier accepted an offer', async () => {
    render('/partners', <CarriersPage />, '/partners?carrier=c-01');
    await userEvent.click(await screen.findByRole('button', { name: 'Record that the carrier accepted trip T-0421' }));
    const offer = await screen.findByTestId('carrier-offer');
    await waitFor(() => expect(offer).toHaveTextContent('Accepted'));
    expect(within(offer).queryByRole('button')).not.toBeInTheDocument();
  });

  it('VAT refund: card import asks for a file before uploading', async () => {
    render('/finance/vat-refunds', <VatRefundsPage />);
    await userEvent.click(await screen.findByRole('button', { name: 'Import card receipts' }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Import' }));
    expect(await within(dialog).findByText('Choose a file.')).toBeInTheDocument();
    expect(within(dialog).getByLabelText('CSV file')).toHaveAttribute('aria-invalid', 'true');
  });
});
