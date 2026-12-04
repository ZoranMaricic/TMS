import { QueryClientProvider } from '@tanstack/react-query';
import { configureApi, platformAntiforgery } from '@tms/api-client';
import { ThemeProvider, ToastProvider } from '@tms/ui';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { I18nextProvider } from 'react-i18next';
import { RouterProvider } from 'react-router';
import { i18n } from './i18n';
import { queryClient } from './lib/queryClient';
import { router } from './router';
import './index.css';

// Platform admins have their own session; a stale antiforgery token is refreshed from the platform endpoint.
configureApi({ antiforgeryPath: '/api/platform/auth/antiforgery' });

async function enableMocks() {
  if (import.meta.env.VITE_API_MOCKS !== 'true') {
    await platformAntiforgery().catch(() => undefined);
    return;
  }
  const { startPlatformMockWorker } = await import('@tms/api-client/mocks/platform-browser');
  await startPlatformMockWorker();
}

void enableMocks().then(() => {
  createRoot(document.getElementById('root')!).render(
    <StrictMode>
      <I18nextProvider i18n={i18n}>
        <ThemeProvider>
          <QueryClientProvider client={queryClient}>
            <ToastProvider>
              <RouterProvider router={router} />
            </ToastProvider>
          </QueryClientProvider>
        </ThemeProvider>
      </I18nextProvider>
    </StrictMode>,
  );
});
