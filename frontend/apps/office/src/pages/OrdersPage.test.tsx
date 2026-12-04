import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import en from '../locales/en.json';
import sr from '../locales/sr-Latn.json';
import { OrdersPage } from './OrdersPage';

const server = createMockServer();
beforeAll(() => server.listen());
beforeEach(() => resetDb());
afterAll(() => server.close());

const renderOrders = (path = '/orders') =>
  renderWithProviders(null, { namespace: 'office', resources: { 'sr-Latn': sr, en }, routes: [{ path: '/orders', element: <OrdersPage /> }], language: 'en', initialPath: path });

const bodyRows = () => screen.getAllByRole('row').slice(1);

describe('OrdersPage', () => {
  it('lists orders and narrows them with quick views', async () => {
    renderOrders();
    expect(await screen.findByRole('heading', { name: 'Orders' })).toBeInTheDocument();
    await screen.findByText('N-2026-0184');
    expect(bodyRows()).toHaveLength(13);
    await userEvent.click(screen.getByRole('button', { name: /^With a problem/ }));
    await waitFor(() => expect(bodyRows()).toHaveLength(6));
    expect(screen.getByRole('button', { name: /^With a problem/ })).toHaveAttribute('aria-pressed', 'true');
  });

  it('opens the side detail for a row', async () => {
    renderOrders();
    await userEvent.click(await screen.findByRole('button', { name: 'Open details of N-2026-0184' }));
    const drawer = await screen.findByRole('dialog');
    expect(drawer).toHaveTextContent('N-2026-0184');
    expect(within(drawer).getByRole('link', { name: 'Open order' })).toHaveAttribute('href', '/orders/N-2026-0184');
  });

  it('shows the bulk bar when rows are selected', async () => {
    renderOrders();
    await userEvent.click(await screen.findByRole('checkbox', { name: 'Select N-2026-0191' }));
    await userEvent.click(screen.getByRole('checkbox', { name: 'Select N-2026-0190' }));
    expect(screen.getByText('2 orders selected')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /export csv/i })).toBeInTheDocument();
  });

  it('hides and shows columns from the column chooser', async () => {
    renderOrders();
    await screen.findByText('N-2026-0184');
    expect(screen.queryByRole('columnheader', { name: /Owner/ })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: /^Columns/ }));
    await userEvent.click(await screen.findByRole('checkbox', { name: 'Owner' }));
    expect(await screen.findByRole('columnheader', { name: /Owner/ })).toBeInTheDocument();
    expect(JSON.parse(localStorage.getItem('tms-columns-orders') ?? '{}').columns).toContain('owner');
  });
});
