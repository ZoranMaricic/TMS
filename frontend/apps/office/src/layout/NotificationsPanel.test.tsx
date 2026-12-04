import { useNotifications } from '@tms/api-client';
import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import en from '../locales/en.json';
import sr from '../locales/sr-Latn.json';
import { NotificationsPanel } from './NotificationsPanel';

const server = createMockServer();
beforeAll(() => server.listen());
beforeEach(() => resetDb());
afterAll(() => server.close());

function Bell() {
  const n = useNotifications();
  const unread = n.data?.unread ?? 0;
  return (
    <NotificationsPanel unread={unread}>
      <button type="button">bell {unread}</button>
    </NotificationsPanel>
  );
}

describe('NotificationsPanel', () => {
  it('groups notifications, filters unread and marks all read', async () => {
    renderWithProviders(null, { namespace: 'office', resources: { 'sr-Latn': sr, en }, routes: [{ path: '/', element: <Bell /> }], language: 'en' });
    await userEvent.click(await screen.findByRole('button', { name: 'bell 3' }));
    expect(await screen.findAllByTestId('notification')).toHaveLength(6);
    expect(screen.getByRole('region', { name: 'Today' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Earlier' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('radio', { name: 'Unread 3' }));
    expect(screen.getAllByTestId('notification')).toHaveLength(3);
    await userEvent.click(screen.getByRole('button', { name: 'Mark all as read' }));
    await waitFor(() => expect(screen.getByText('Nothing unread')).toBeInTheDocument());
  });
});
