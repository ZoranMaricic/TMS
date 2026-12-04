import { createMockServer, db, resetDb } from '@tms/api-client/mocks/node';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import en from '../locales/en.json';
import sr from '../locales/sr-Latn.json';
import { tr } from '../../../../test/tr';
import { StopPage } from './StopPage';

const s = (key: string, params?: Record<string, string | number>) => tr(sr, 'sr-Latn', key, params);

const server = createMockServer();
beforeAll(() => server.listen());
beforeEach(() => resetDb());
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const renderStop = () =>
  renderWithProviders(null, { namespace: 'driver', resources: { 'sr-Latn': sr, en }, routes: [{ path: '/stops/:id', element: <StopPage /> }], initialPath: '/stops/st-3' });

describe('StopPage', () => {
  it('shows one big next-step action and advances after server confirmation', async () => {
    renderStop();
    const btn = await screen.findByTestId('stop-action');
    expect(btn).toHaveTextContent(s('events.arrived.action'));
    expect(screen.getByText(s('stop.nextStep', { step: s('events.unloadingCompleted.step') }))).toBeInTheDocument();
    await userEvent.click(btn);
    await waitFor(() => expect(screen.getByTestId('stop-action')).toHaveTextContent(s('events.unloadingCompleted.action')));
  });

  it('retries a failed send with the same Idempotency-Key and records the event once', async () => {
    const keys: string[] = [];
    let fail = true;
    server.use(
      http.post('/api/driver/stops/:id/events', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key') ?? '');
        if (fail) {
          fail = false;
          return HttpResponse.error();
        }
        return undefined; // fall through to the default mock handler
      }),
    );
    renderStop();
    await userEvent.click(await screen.findByTestId('stop-action'));
    expect(await screen.findByText(s('send.notSentInline'))).toBeInTheDocument();
    expect(screen.getByTestId('stop-action')).toHaveTextContent(s('send.retryAction', { action: s('events.arrived.action') }));
    await userEvent.click(screen.getByTestId('stop-action'));
    await waitFor(() => expect(screen.getByTestId('stop-action')).toHaveTextContent(s('events.unloadingCompleted.action')));
    expect(keys).toHaveLength(2);
    expect(keys[0]).toBeTruthy();
    expect(keys[1]).toBe(keys[0]);
    expect(db.driverStops['st-3']!.events.filter((e) => e.type === 'arrived')).toHaveLength(1);
  });

  it('disables write actions offline and explains why', async () => {
    Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => false });
    try {
      renderStop();
      const btn = await screen.findByTestId('stop-action');
      expect(btn).toHaveAttribute('aria-disabled', 'true');
      expect(btn).toHaveAccessibleDescription(s('offline.actionsDisabled'));
    } finally {
      Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => true });
    }
  });
});
