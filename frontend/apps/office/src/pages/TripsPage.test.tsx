import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import en from '../locales/en.json';
import sr from '../locales/sr-Latn.json';
import { TripsPage } from './TripsPage';

const server = createMockServer();
beforeAll(() => server.listen());
beforeEach(() => resetDb());
afterAll(() => server.close());

const renderTrips = (path = '/trips') =>
  renderWithProviders(null, { namespace: 'office', resources: { 'sr-Latn': sr, en }, routes: [{ path: '/trips', element: <TripsPage /> }], language: 'en', initialPath: path });

const bodyRows = () => screen.getAllByRole('row').slice(1);

describe('TripsPage', () => {
  it('shows status as text and filters by trip type', async () => {
    renderTrips();
    expect(await screen.findByRole('heading', { name: 'Trips' })).toBeInTheDocument();
    await screen.findByText('T-0415');
    const all = bodyRows().length;
    expect(screen.getByRole('row', { name: /T-0415/ })).toHaveTextContent('Conflict');
    await userEvent.click(screen.getByRole('radio', { name: 'Subcontracted' }));
    await waitFor(() => expect(bodyRows().length).toBeLessThan(all));
    bodyRows().forEach((r) => expect(r).toHaveTextContent('subcontracted'));
  });

  it('opens the trip detail from the URL', async () => {
    renderTrips('/trips?trip=T-0411');
    const drawer = await screen.findByRole('dialog');
    expect(drawer).toHaveTextContent('T-0411');
    expect(within(drawer).getByRole('link', { name: 'Open in dispatch' })).toBeInTheDocument();
  });
});
