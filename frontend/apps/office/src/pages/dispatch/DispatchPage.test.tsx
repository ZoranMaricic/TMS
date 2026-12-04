import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../../test/render';
import en from '../../locales/en.json';
import sr from '../../locales/sr-Latn.json';
import { reorderForLot } from '../../lib/dispatch';
import { commonSr, formatLongDate } from '@tms/ui';
import { tr } from '../../../../../test/tr';
import { DispatchPage } from './DispatchPage';

const s = (key: string, params?: Record<string, string | number>) => tr(sr, 'sr-Latn', key, params);
const c = (key: string, params?: Record<string, string | number>) => tr(commonSr, 'sr-Latn', key, params);
const overload = s('problem.segment_capacity_exceeded', { segment: 'B → C', load: 14, limit: 13, unit: tr(sr, 'sr-Latn', 'enum.unit.pallets') });

const server = createMockServer();
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
beforeEach(() => resetDb());
afterAll(() => server.close());

const renderPlanner = () =>
  renderWithProviders(null, { namespace: 'office', resources: { 'sr-Latn': sr, en }, routes: [{ path: '/dispatch', element: <DispatchPage /> }], initialPath: '/dispatch' });

describe('DispatchPage', () => {
  it('shows the hatched draft banner with the problem count and per-segment conflict', async () => {
    renderPlanner();
    expect(await screen.findByRole('heading', { name: s('dispatch.title', { date: formatLongDate('2026-12-02T12:00:00Z', 'sr-Latn').replace(/ \d{4}\.?$/, '') }) })).toBeInTheDocument();
    const banner = screen.getByRole('region', { name: c('draft.title') });
    expect(banner.className).toMatch(/hatch-banner/);
    expect(within(banner).getByText(new RegExp(s('dispatch.problemsToResolve', { count: 2 })))).toBeInTheDocument();
    expect(screen.getByText(overload)).toBeInTheDocument();
  });

  it('assigns a lot through the "Dodeli turi ▾" menu (drag-and-drop alternative)', async () => {
    renderPlanner();
    const lot = await screen.findByTestId('lot-L-0191');
    await userEvent.click(within(lot).getByRole('button', { name: s('dispatch.lot.assignAria', { order: 'N-2026-0191' }) }));
    await userEvent.click(await screen.findByRole('menuitem', { name: /T-0416/ }));
    const trip = screen.getByTestId('trip-T-0416');
    await waitFor(() => expect(within(trip).getByText(/\+4 pal · N-0191/)).toBeInTheDocument());
  });

  it('keeps the draft and shows the server conflict on 409, then confirms after fixes', async () => {
    renderPlanner();
    await userEvent.click(await screen.findByTestId('confirm-plan'));
    expect(await screen.findByText(s('dispatch.confirm.rejectedTitle'))).toBeInTheDocument();
    expect(screen.getByText(new RegExp(`${c('states.requestId', { id: '' })}req_`))).toBeInTheDocument();
    expect(screen.getByTestId('trip-T-0415')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: s('dispatch.problem.moveTo', { trip: 'T-0416' }) }));
    await waitFor(() => expect(screen.queryByText(overload)).not.toBeInTheDocument());
    await userEvent.click(screen.getByRole('button', { name: new RegExp(s('dispatch.vehicle.replace')) }));
    await userEvent.click(await screen.findByRole('menuitem', { name: /NS-456-BB/ }));
    await waitFor(() => expect(screen.getByText(new RegExp(s('dispatch.noProblems')))).toBeInTheDocument());

    await userEvent.click(screen.getByTestId('confirm-plan'));
    expect(await screen.findByText(new RegExp(s('dispatch.toast.confirmed', { trip: 'T-0415', version: 4 })))).toBeInTheDocument();
  });
});

describe('reorderForLot', () => {
  it('moves the problem lot to unload before the others load', () => {
    const trip = {
      stops: [
        { id: 'a', lotId: 'L1' },
        { id: 'b', lotId: 'L2' },
        { id: 'c', lotId: 'L2' },
        { id: 'd', lotId: 'L1' },
      ],
    } as Parameters<typeof reorderForLot>[0];
    expect(reorderForLot(trip, 'L2')).toEqual(['b', 'c', 'a', 'd']);
  });
});
