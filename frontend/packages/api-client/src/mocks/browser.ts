import { setupWorker } from 'msw/browser';
import { handlers, mockConfig } from './handlers';
import { db, resetDb } from './db';

/** Starts the MSW service worker. Only imported when VITE_API_MOCKS=true. */
export async function startMockWorker() {
  const worker = setupWorker(...handlers);
  await worker.start({
    onUnhandledFrame: 'bypass',
    quiet: true,
  });
  // Dev helpers for manual testing of edge states (see README → "Mock scenarios").
  (window as unknown as { __tmsMock: unknown }).__tmsMock = {
    db: () => db,
    reset: resetDb,
    latency: (ms: number) => (mockConfig.latency = ms),
    conflictNextSave: () => localStorage.setItem('tms-mock-conflict', '1'),
    failNextDriverRequest: () => localStorage.setItem('tms-mock-fail-next', '1'),
  };
  return worker;
}
