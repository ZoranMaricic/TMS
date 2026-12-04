import { ensureAntiforgery, isApiError } from '@tms/api-client';
import { ThemeProvider, ToastProvider } from '@tms/ui';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { I18nextProvider } from 'react-i18next';
import { RouterProvider } from 'react-router';
import { i18n } from './i18n';
import { router } from './router';
import './index.css';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 15_000,
      networkMode: 'always',
      retry: (count, err) => (isApiError(err) && err.status >= 400 && err.status < 500 ? false : count < 2),
    },
    mutations: { retry: false, networkMode: 'always' },
  },
});

async function boot() {
  if (import.meta.env.VITE_API_MOCKS === 'true') {
    const { startMockWorker } = await import('@tms/api-client/mocks/browser');
    await startMockWorker();
  } else {
    await ensureAntiforgery().catch(() => undefined);
  }
  if (import.meta.env.VITE_API_MOCKS !== 'true' && 'serviceWorker' in navigator) {
    const { registerSW } = await import('virtual:pwa-register');
    registerSW({ immediate: true });
  }
}

void boot().then(() => {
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
