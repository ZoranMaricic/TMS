import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import en from '../locales/en.json';
import sr from '../locales/sr-Latn.json';
import { tr } from '../../../../test/tr';
import { OverviewPage } from './OverviewPage';

const s = (key: string, params?: Record<string, string | number>) => tr(sr, 'sr-Latn', key, params);

const server = createMockServer();
beforeAll(() => server.listen());
beforeEach(() => resetDb());
afterAll(() => server.close());

const renderOverview = (language: 'sr-Latn' | 'en' = 'sr-Latn') =>
  renderWithProviders(null, { namespace: 'office', resources: { 'sr-Latn': sr, en }, routes: [{ path: '/', element: <OverviewPage /> }], language });

describe('OverviewPage (exceptions inbox)', () => {
  it('labels urgency with text (urgent / today / watch), not only colour', async () => {
    renderOverview();
    expect(await screen.findAllByTestId('exception-row')).toHaveLength(5);
    // first five shown, the rest behind "show all"
    await userEvent.click(screen.getByRole('button', { name: s('overview.showAll', { count: 7 }) }));
    const rows = screen.getAllByTestId('exception-row');
    expect(rows).toHaveLength(7);
    expect(rows[0]).toHaveTextContent(s('overview.urgency.urgent'));
    expect(rows[0]).toHaveTextContent(s('work.segment_capacity_exceeded.title', { segment: 'B → C' }));
    expect(rows.some((r) => r.textContent?.startsWith(s('overview.urgency.today')))).toBe(true);
    expect(rows.at(-1)).toHaveTextContent(s('overview.urgency.watch'));
    expect(rows.at(-1)).toHaveTextContent(s('work.resource_document_expiring.title', { document: s('enum.document.technicalInspection') }));
  });

  it('filters by category', async () => {
    renderOverview();
    await screen.findAllByTestId('exception-row');
    await userEvent.click(screen.getByRole('button', { name: `${s('overview.filters.money')} 1` }));
    const rows = screen.getAllByTestId('exception-row');
    expect(rows).toHaveLength(1);
    expect(within(rows[0]!).getByRole('link', { name: s('action.record_payment') })).toHaveAttribute('href', '/finance/invoices/F-2026-0098');
  });

  it('formats amounts per locale', async () => {
    renderOverview('en');
    await userEvent.click(await screen.findByRole('button', { name: tr(en, 'en', 'overview.showAll', { count: 7 }) }));
    expect(await screen.findByText(tr(en, 'en', 'work.invoice_overdue.detail', { client: '[Klijent]', open: 'EUR 620.00', total: 'EUR 1,240.00' }))).toBeInTheDocument();
    // Today: KPI strip, trips of the day, weekly results
    expect(await screen.findByTestId('trips-today')).toHaveTextContent('T-0411');
    expect(await screen.findByTestId('weekly-chart')).toHaveTextContent('EUR 3,640');
    expect(screen.getByRole('heading', { name: tr(en, 'en', 'overview.title') })).toBeInTheDocument();
  });
});
