import { NotFound } from '@tms/ui';
import { createBrowserRouter, Link, type RouteObject } from 'react-router';
import { useTranslation } from 'react-i18next';
import { AdminLayout } from './layout/AdminLayout';

const page = <K extends string>(load: () => Promise<Record<K, React.ComponentType>>, name: K): RouteObject['lazy'] => async () => ({
  Component: (await load())[name],
});

function Missing() {
  const { t } = useTranslation();
  return <NotFound action={<Link to="/">{t('nav.companies')}</Link>} />;
}

export const routes: RouteObject[] = [
  {
    path: '/',
    element: <AdminLayout />,
    children: [
      { index: true, lazy: page(() => import('./pages/CompaniesPage'), 'CompaniesPage') },
      { path: 'companies/new', lazy: page(() => import('./pages/NewCompanyPage'), 'NewCompanyPage') },
      { path: 'companies/:key', lazy: page(() => import('./pages/CompanyPage'), 'CompanyPage') },
      { path: 'demo', lazy: page(() => import('./pages/DemoPage'), 'DemoPage') },
      { path: 'admins', lazy: page(() => import('./pages/AdminsPage'), 'AdminsPage') },
      { path: '*', element: <Missing /> },
    ],
  },
];

export const router = createBrowserRouter(routes);
