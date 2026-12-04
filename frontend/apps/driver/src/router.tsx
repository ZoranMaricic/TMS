import { createBrowserRouter } from 'react-router';
import { DriverShell } from './components/DriverShell';
import { DocumentPage } from './pages/DocumentPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { SettingsPage } from './pages/SettingsPage';
import { StopPage } from './pages/StopPage';
import { TripPage } from './pages/TripPage';
import { TripsPage } from './pages/TripsPage';

export const routes = [
  {
    element: <DriverShell />,
    children: [
      { index: true, element: <TripsPage /> },
      { path: 'trips/:id', element: <TripPage /> },
      { path: 'stops/:id', element: <StopPage /> },
      { path: 'stops/:id/document', element: <DocumentPage /> },
      { path: 'settings', element: <SettingsPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
];

export const router = createBrowserRouter(routes);
