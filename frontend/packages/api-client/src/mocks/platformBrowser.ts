import { setupWorker } from 'msw/browser';
import { mockConfig } from './config';
import { platformHandlers, resetPlatformMock } from './platform';

/** MSW worker for apps/admin (VITE_API_MOCKS=true). Sign in with MOCK_PLATFORM_ADMIN (see README). */
export async function startPlatformMockWorker() {
  const worker = setupWorker(...platformHandlers);
  await worker.start({ onUnhandledFrame: 'bypass', quiet: true });
  (window as unknown as { __tmsMock: unknown }).__tmsMock = { reset: resetPlatformMock, latency: (ms: number) => (mockConfig.latency = ms) };
  return worker;
}
