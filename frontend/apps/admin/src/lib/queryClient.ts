import { isApiError } from '@tms/api-client';
import { QueryClient } from '@tanstack/react-query';

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 15_000,
      // never retry client errors (403/404/409/422); retry transient ones twice
      retry: (count, err) => (isApiError(err) && err.status >= 400 && err.status < 500 ? false : count < 2),
    },
    mutations: { retry: false },
  },
});
