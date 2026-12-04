import { setupServer } from 'msw/node';
import { mockConfig } from './config';
import { platformHandlers } from './platform';

export { MOCK_PLATFORM_ADMIN, resetPlatformMock, signInPlatformMock, platformHandlers } from './platform';

/** MSW server for the admin app's Vitest tests. Latency is 0 in tests. */
export function createPlatformMockServer() {
  mockConfig.latency = 0;
  return setupServer(...platformHandlers);
}
