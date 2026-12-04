import { QueryClientProvider } from '@tanstack/react-query';
import { ensureAntiforgery } from '@tms/api-client';
import { ThemeProvider, ToastProvider } from '@tms/ui';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { I18nextProvider } from 'react-i18next';
import { RouterProvider } from 'react-router';
import { i18n } from './i18n';
import { queryClient } from './lib/queryClient';
import { router } from './router';
import './index.css';

async function enableMocks() {
  if (import.meta.env.VITE_API_MOCKS !== 'true') {
    // real backend: get the antiforgery cookie before any write (ignored if the API is down)
    await ensureAntiforgery().catch(() => undefined);
    return;
  }
  const { startMockWorker } = await import('@tms/api-client/mocks/browser');
  await startMockWorker();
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
