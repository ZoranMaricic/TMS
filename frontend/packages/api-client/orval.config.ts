import { defineConfig } from 'orval';

/**
 * Generates TypeScript types + TanStack Query hooks from the backend's OpenAPI document.
 *   pnpm api:generate        (from frontend/)
 * Input: ../../../backend/openapi.json  (written by the .NET build)
 * Output: src/generated/{endpoints,model}
 * Generated hooks call `orvalFetch` (src/http.ts) so they share cookie auth, antiforgery,
 * Accept-Language, Idempotency-Key and ProblemDetails → ApiError handling.
 */
export default defineConfig({
  tms: {
    input: {
      target: '../../../backend/openapi.json',
    },
    output: {
      mode: 'tags-split',
      target: 'src/generated/endpoints',
      schemas: 'src/generated/model',
      client: 'react-query',
      httpClient: 'fetch',
      clean: true,
      override: {
        mutator: { path: 'src/http.ts', name: 'orvalFetch' },
        query: { useQuery: true, useMutation: true, signal: true },
      },
    },
  },
});
