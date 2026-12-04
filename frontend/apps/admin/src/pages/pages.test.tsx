import { createPlatformMockServer, resetPlatformMock, signInPlatformMock } from '@tms/api-client/mocks/platform-node';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../../../test/render';
import { AuthGate } from '../components/AuthGate';
import en from '../locales/en.json';
import sr from '../locales/sr-Latn.json';
import { CompaniesPage } from './CompaniesPage';
import { CompanyPage } from './CompanyPage';
import { DemoPage } from './DemoPage';
import { NewCompanyPage } from './NewCompanyPage';

const server = createPlatformMockServer();
beforeAll(() => server.listen());
beforeEach(() => resetPlatformMock());
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const render = (path: string, element: React.ReactNode, initialPath = path) =>
  renderWithProviders(null, { namespace: 'admin', resources: { 'sr-Latn': sr, en }, routes: [{ path, element }], language: 'en', initialPath });

describe('platform admin app', () => {
  it('asks a signed-out visitor to sign in, then shows the companies', async () => {
    render(
      '/',
      <AuthGate>
        <CompaniesPage />
      </AuthGate>,
    );
    await userEvent.type(await screen.findByLabelText('Email'), 'admin@svercer.example');
    await userEvent.type(screen.getByLabelText('Password'), 'Platforma-2026!');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(await screen.findByRole('heading', { name: 'Companies' })).toBeInTheDocument();
    expect(await screen.findAllByTestId('company-row')).toHaveLength(4);
    expect(screen.getByText('4 companies · 3 active')).toBeInTheDocument();
  });

  it('new company: key follows the name, reserved keys are refused live, success shows the addresses', async () => {
    signInPlatformMock();
    render('/companies/new', <NewCompanyPage />);
    await userEvent.type(await screen.findByLabelText('Company name'), 'Vuković Prevoz d.o.o.');
    const key = screen.getByLabelText('Key');
    expect(key).toHaveValue('vukovic-prevoz');
    expect(screen.getByText('vukovic-prevoz-driver.svercer.com')).toBeInTheDocument();
    await userEvent.clear(key);
    await userEvent.type(key, 'api');
    expect(await screen.findByText('“api” is reserved. Choose another key.')).toBeInTheDocument();
    expect(key).toHaveAttribute('aria-invalid', 'true');
    await userEvent.clear(key);
    await userEvent.type(key, 'vukovic');
    await userEvent.type(screen.getByLabelText('Email'), 'admin@vukovic.example');
    await userEvent.type(screen.getByLabelText('Full name'), 'Nenad Vuković');
    await userEvent.type(screen.getByLabelText('Password', { selector: 'input' }), 'Vukovic-Prevoz-2026');
    await userEvent.click(screen.getByRole('button', { name: 'Create company' }));
    const done = await screen.findByTestId('company-created');
    expect(done).toHaveTextContent('https://vukovic.svercer.com');
    expect(done).toHaveTextContent('https://vukovic-driver.svercer.com');
    expect(within(done).queryByTestId('generated-password')).not.toBeInTheDocument();
  });

  it('company detail: deactivation needs confirmation and updates the status', async () => {
    signInPlatformMock();
    render('/companies/:key', <CompanyPage />, '/companies/petrovic');
    await userEvent.click(await screen.findByRole('button', { name: 'Deactivate' }));
    const dialog = await screen.findByRole('dialog', { name: 'Deactivate Petrović Trans d.o.o.?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Deactivate' }));
    await waitFor(() => expect(screen.getAllByText('Deactivated').length).toBeGreaterThan(0));
    expect(screen.getByRole('button', { name: 'Activate' })).toBeInTheDocument();
  });

  it('company detail: hosts are checked like the server does, and a taken host is shown on the field', async () => {
    signInPlatformMock();
    render('/companies/:key', <CompanyPage />, '/companies/drina');
    const hosts = await screen.findByLabelText('Addresses (hosts)');
    expect(hosts).toHaveValue('drina.svercer.com\ndrina-driver.svercer.com');
    await userEvent.type(hosts, '\nbad_host');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('“bad_host” isn’t a valid host name.')).toBeInTheDocument();
    await userEvent.clear(hosts);
    await userEvent.type(hosts, 'drina.svercer.com\npetrovic.svercer.com');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Host petrovic.svercer.com is already taken.')).toBeInTheDocument();
    expect(hosts).toHaveAttribute('aria-invalid', 'true');
  });

  it('demo: the reset form is hidden when the server turns demo reset off', async () => {
    resetPlatformMock({ demoResetEnabled: false });
    signInPlatformMock();
    render('/demo', <DemoPage />);
    expect(await screen.findByText('Resetting the demo is turned off on this server.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Reset demo data' })).not.toBeInTheDocument();
  });
});
