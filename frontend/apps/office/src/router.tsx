import { createBrowserRouter, Navigate, type RouteObject } from 'react-router';
import { AppLayout } from './layout/AppLayout';
import { OverviewPage } from './pages/OverviewPage';

/** Route-level code splitting: each workspace screen is its own chunk. */
const page = <K extends string>(load: () => Promise<Record<K, React.ComponentType>>, name: K): RouteObject['lazy'] => async () => ({
  Component: (await load())[name],
});

export const routes: RouteObject[] = [
  // Platform administration: outside any company (no company sign-in). It uses the platform key, a server
  // secret, so it exists only in dev builds or builds made with VITE_PLATFORM_ADMIN=true.
  ...(import.meta.env.DEV || import.meta.env.VITE_PLATFORM_ADMIN === 'true'
    ? [{ path: 'platform', lazy: page(() => import('./pages/PlatformPage'), 'PlatformShell') }]
    : []),
  {
    element: <AppLayout />,
    children: [
      { index: true, element: <OverviewPage /> },
      { path: 'sales', element: <Navigate to="/sales/inquiries/U-0093" replace /> },
      { path: 'sales/inquiries/:number', lazy: page(() => import('./pages/InquiryPage'), 'InquiryPage') },
      { path: 'sales/orders/new', lazy: page(() => import('./pages/OrderDraftPage'), 'NewOrderStart') },
      { path: 'sales/orders/:number/draft', lazy: page(() => import('./pages/OrderDraftPage'), 'OrderDraftPage') },
      { path: 'orders', lazy: page(() => import('./pages/OrdersPage'), 'OrdersPage') },
      { path: 'trips', lazy: page(() => import('./pages/TripsPage'), 'TripsPage') },
      { path: 'orders/:number', lazy: page(() => import('./pages/OrderPage'), 'OrderPage') },
      { path: 'dispatch', lazy: page(() => import('./pages/dispatch/DispatchPage'), 'DispatchPage') },
      { path: 'fleet', lazy: page(() => import('./pages/FleetPage'), 'FleetPage') },
      { path: 'finance', element: <Navigate to="/finance/settlements/T-0412" replace /> },
      { path: 'finance/settlements/:trip', lazy: page(() => import('./pages/SettlementPage'), 'SettlementPage') },
      { path: 'finance/invoices/draft/:order', lazy: page(() => import('./pages/InvoiceDraftPage'), 'InvoiceDraftPage') },
      { path: 'finance/invoices/:number', lazy: page(() => import('./pages/InvoicePage'), 'InvoicePage') },
      { path: 'partners', lazy: page(() => import('./pages/modules/CarriersPage'), 'CarriersPage') },
      { path: 'code-lists', lazy: page(() => import('./pages/modules/CodeListsPage'), 'CodeListsPage') },
      { path: 'finance/banks', lazy: page(() => import('./pages/modules/BanksPage'), 'BanksPage') },
      { path: 'finance/payroll', lazy: page(() => import('./pages/modules/PayrollPage'), 'PayrollPage') },
      { path: 'finance/vat-refunds', lazy: page(() => import('./pages/modules/VatRefundsPage'), 'VatRefundsPage') },
      { path: 'finance/excise', lazy: page(() => import('./pages/modules/ExcisePage'), 'ExcisePage') },
      { path: 'settings', lazy: page(() => import('./pages/SettingsPage'), 'SettingsPage') },
      { path: '*', lazy: page(() => import('./pages/NotFoundPage'), 'NotFoundPage') },
    ],
  },
];

export const router = createBrowserRouter(routes);
