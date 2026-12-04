import { setupServer } from 'msw/node';
import { handlers, mockConfig } from './handlers';

export { resetDb, db } from './db';
export { handlers, mockConfig };

/** MSW server for Vitest (jsdom). Latency is 0 in tests. */
export function createMockServer() {
  mockConfig.latency = 0;
  return setupServer(...handlers);
}
