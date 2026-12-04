import { createI18n, ThemeProvider, ToastProvider, type Language } from '@tms/ui';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import type { ReactElement, ReactNode } from 'react';
import { I18nextProvider } from 'react-i18next';
import { createMemoryRouter, RouterProvider, type RouteObject } from 'react-router';

/** Renders with i18n (given app namespace), theme, toast and a fresh QueryClient. */
export function renderWithProviders(
  ui: ReactElement | null,
  opts: { namespace?: string; resources?: Record<Language, Record<string, unknown>>; language?: Language; routes?: RouteObject[]; initialPath?: string } = {},
) {
  const i18n = createI18n({
    namespace: opts.namespace ?? 'app',
    resources: opts.resources ?? { 'sr-Latn': {}, en: {} },
    language: 'language' in opts ? opts.language : 'sr-Latn',
  });
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  const wrap = (children: ReactNode) => (
    <I18nextProvider i18n={i18n}>
      <ThemeProvider>
        <QueryClientProvider client={queryClient}>
          <ToastProvider>{children}</ToastProvider>
        </QueryClientProvider>
      </ThemeProvider>
    </I18nextProvider>
  );
  if (opts.routes) {
    const router = createMemoryRouter(opts.routes, { initialEntries: [opts.initialPath ?? '/'] });
    return { i18n, queryClient, router, ...render(wrap(<RouterProvider router={router} />)) };
  }
  return { i18n, queryClient, ...render(wrap(ui)) };
}
