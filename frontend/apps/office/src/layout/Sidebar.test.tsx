import { useMe } from '@tms/api-client';
import { createMockServer, resetDb } from '@tms/api-client/mocks/node';
import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import { AuthGate } from '../components/AuthGate';
import en from '../locales/en.json';
import sr from '../locales/sr-Latn.json';
import { Sidebar } from './Sidebar';

const server = createMockServer();
beforeAll(() => server.listen());
beforeEach(() => {
  resetDb();
  localStorage.clear();
  sessionStorage.clear();
});
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

function Shell() {
  const me = useMe();
  return (
    <AuthGate me={me}>
      <Sidebar />
    </AuthGate>
  );
}
const render = () => renderWithProviders(null, { namespace: 'office', resources: { 'sr-Latn': sr, en }, routes: [{ path: '/', element: <Shell /> }], language: 'en', initialPath: '/' });

describe('sidebar profile menu', () => {
  it('shows who is signed in, signs out to the sign-in form, and forgets per-user state', async () => {
    localStorage.setItem('tms-notifications-read', '["n1"]');
    render();
    await userEvent.click(await screen.findByRole('button', { name: 'Profile: Ana Marković, Dispatcher' }));
    const menu = await screen.findByTestId('profile-menu');
    expect(menu).toHaveTextContent('Data scope: Primer firma d.o.o.');
    await userEvent.click(screen.getByRole('button', { name: 'Sign out' }));
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Profile:/ })).not.toBeInTheDocument();
    expect(localStorage.getItem('tms-notifications-read')).toBeNull();
  });

  it('works by keyboard, with the rail collapsed', async () => {
    localStorage.setItem('tms-rail', 'collapsed');
    render();
    const trigger = await screen.findByRole('button', { name: 'Profile: Ana Marković, Dispatcher' });
    trigger.focus();
    await userEvent.keyboard('{Enter}');
    const dialog = await screen.findByRole('dialog');
    const signOut = within(dialog).getByRole('button', { name: 'Sign out' });
    signOut.focus();
    await userEvent.keyboard('{Enter}');
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
  });
});

describe('deactivated company', () => {
  it('shows a notice instead of the sign-in form when the server answers tenant_deactivated', async () => {
    const { http, HttpResponse } = await import('msw');
    server.use(
      http.get('/api/auth/me', () =>
        HttpResponse.json({ status: 403, title: 'Forbidden', code: 'tenant_deactivated', params: { tenant: 'Stari Prevoz d.o.o.' } }, { status: 403, headers: { 'Content-Type': 'application/problem+json' } }),
      ),
    );
    render();
    expect(await screen.findByRole('heading', { name: 'Company deactivated' })).toBeInTheDocument();
    expect(screen.getByText('Stari Prevoz d.o.o. is deactivated, so nobody can sign in. Contact the platform administrator.')).toBeInTheDocument();
    expect(screen.queryByLabelText('Email')).not.toBeInTheDocument();
  });
});
